using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Core.Rendering;
using Serilog;
using Image = Adamantium.Imaging.Image;

namespace Adamantium.UI.Rendering;

/// <summary>
/// Renders a detached or live visual off-screen through its own <see cref="RenderCache"/> and returns a
/// device-independent bitmap, like UWP's <c>RenderTargetBitmap</c>. GPU resources are freed before returning.
/// </summary>
public sealed class VisualRenderer : IVisualRenderer, IDisposable
{
    private readonly IGraphicsDeviceService _deviceService;
    private readonly IResourceFactory _resourceFactory;
    private readonly object _deviceLock = new();
    private IGraphicsDevice _device;
    private RenderUnitFactory _renderUnitFactory;
    private GraphicsPresenter _target;
    private RenderCache _cache;
    private readonly object _cacheLock = new();

    // DI singleton. Its render device has its own queue / command pool / fences, but SHARES the one VkDevice with the window
    // loop's device - so an off-screen draw must not run device-wide barriers (DeviceWaitIdle) or submit concurrently with
    // the render thread; the live-snapshot path serializes the GPU half onto the render thread for exactly that reason (see
    // the queue note below).
    public VisualRenderer(IGraphicsDeviceService deviceService, IResourceFactory resourceFactory)
    {
        _deviceService = deviceService;
        _resourceFactory = resourceFactory;
    }

    // The dedicated render device is created on FIRST actual use, not in the ctor: the app loop resolves this singleton and
    // calls the queue drains every frame, and an app that never renders a visual off-screen should not pay for a second
    // render device. Double-checked so the loop-thread record and render-thread draw can't both create one.
    private void EnsureDevice()
    {
        if (_device != null) return;
        lock (_deviceLock)
        {
            if (_device != null) 
                return;
            
            var device = _deviceService.CreateRenderDevice();
            _deviceService.DeviceChangeBegin += OnDeviceChangeBegin;
            _renderUnitFactory = new RenderUnitFactory(device, _resourceFactory);
            _device = device;   // publish LAST: _device != null gates the fast path, so the factory must be ready first
        }
    }

    // The device goes with the main one: what is recorded for it is drawn while it still can be, so everyone who asked is
    // answered, and the next picture makes another.
    private void OnDeviceChangeBegin(object sender, EventArgs e)
    {
        DrawPendingSnapshots();
        Dispose();
    }

    /// <summary>
    /// Renders <paramref name="visual"/> at <paramref name="size"/> (logical) x <paramref name="scale"/> (device px) into a
    /// fresh off-screen target. The visual is HOSTED (reparented) under an off-screen root, so pass a fresh / detached tree.
    /// </summary>
    public ImageSource Render(IUIComponent visual, Size<double> size, double scale = 1.0, Color? clearColor = null)
    {
        if (OperatingSystem.IsBrowser())
        {
            throw new PlatformNotSupportedException(
                "A browser hands a picture over later: ask for it with RequestRender.");
        }

        lock (_cacheLock)
        {
            var built = BuildDetachedCache(visual, size, scale);
            var reading = DrawOffScreen(built.Cache, built.Width, built.Height, clearColor ?? Colors.Transparent);
            return ToBitmap(reading.Result, built.Width, built.Height, scale);
        }
    }

    /// <summary>The ONE cache every bake records into. A cache per bake looked harmless - its units are freed after the
    /// draw - but a cache also owns the batch collectors' GPU RINGS, and those were left behind: a source that changes
    /// every frame exhausted host-visible memory in seconds, and the failed bake then never answered its caller. Reused
    /// exactly as a window reuses its own cache, which is also why a bake no longer re-allocates anything.</summary>
    private RenderCache SharedCache()
    {
        return _cache ??= new RenderCache(new DrawingContext(), _renderUnitFactory);
    }

    // The DEVICE-FREE half of a detached render: host the visual, lay it out and record it into a parallel cache. Split
    // out so the queued path (RequestRender) can run it on the loop thread and leave only the GPU half to the render one.
    private (RenderCache Cache, uint Width, uint Height) BuildDetachedCache(IUIComponent visual, Size<double> size, double scale)
    {
        EnsureDevice();
        // A bake has ONE frame - whatever its text has not rasterized yet would simply be missing from the picture - so
        // glyphs are filled INLINE here, unlike a live window which lets them arrive over the following frames.
        var filling = Adamantium.Graphics.Fonts.FontAtlasStore.SynchronousFill;
        Adamantium.Graphics.Fonts.FontAtlasStore.SynchronousFill = true;
        try
        {
            var root = new VisualRoot(visual, size.Width, size.Height);
            var layoutSize = new Size<double>(size.Width, size.Height);
            ((IMeasurableComponent)root).Measure(layoutSize);
            ((IMeasurableComponent)root).Arrange(new Rect(layoutSize));

            var cache = SharedCache();
            cache.BuildFromVisualTree(root);
            cache.SetContent(SnapshotContent.Subtree);
            cache.ProcessCommands(root.GetProjectionMatrix(), scale);
            return (cache, (uint)Math.Max(1, size.Width * scale), (uint)Math.Max(1, size.Height * scale));
        }
        finally
        {
            Adamantium.Graphics.Fonts.FontAtlasStore.SynchronousFill = filling;
        }
    }

    /// <summary>Parses AUML markup into a fresh visual and renders it (UWP <c>XamlReader.Load</c> + RenderTargetBitmap).</summary>
    public ImageSource Render(string aumlText, Size<double> size, double scale = 1.0, Color? clearColor = null)
    {
        return AumlLoader.Load(aumlText).Root is IUIComponent visual ? Render(visual, size, scale, clearColor) : null;
    }

    /// <summary>Renders <paramref name="visual"/> at its OWN desired size (measured unconstrained) - the WPF/UWP
    /// RenderTargetBitmap default when no size is given, so the whole element is captured, never clipped.</summary>
    public ImageSource Render(IUIComponent visual, double scale = 1.0, Color? clearColor = null)
    {
        ((IMeasurableComponent)visual).Measure(new Size<double>(4096, 4096));
        var d = ((IMeasurableComponent)visual).DesiredSize;
        return Render(visual, new Size<double>(Math.Max(1, d.Width), Math.Max(1, d.Height)), scale, clearColor);
    }

    /// <summary>Parses AUML and renders it at the tree's own desired size (auto-fit, never clipped).</summary>
    public ImageSource Render(string aumlText, double scale = 1.0, Color? clearColor = null)
    {
        return AumlLoader.Load(aumlText).Root is IUIComponent visual ? Render(visual, scale, clearColor) : null;
    }

    // ------------------------------------------------------------------------------------------------------------------
    // Live snapshots mirror the window's record/apply split: RecordPendingSnapshots reads the live tree on the loop thread
    // (device-free), DrawPendingSnapshots draws and reads back on the render thread, which owns the shared VkDevice.
    // ------------------------------------------------------------------------------------------------------------------
    private readonly ConcurrentQueue<SnapshotRequest> _recordQueue = new();
    private readonly ConcurrentQueue<(IUIComponent visual, Size<double> size, double scale, Color clear, Action<ImageSource> onReady)> _detachedQueue = new();
    private readonly ConcurrentQueue<(RenderCache cache, uint width, uint height, Color clear, double scale, Action<ImageSource> onReady)> _drawQueue = new();

    /// <summary>UI-thread API: request a snapshot of a LIVE on-screen element. It is recorded on the loop thread and drawn on
    /// the render thread (never racing or hanging the window's render); <paramref name="onReady"/> is invoked back on the UI
    /// thread with the resulting bitmap (or null if the element has no visible size). Wakes the loop to pick it up. An
    /// element in no tree - a drag ghost's template - is hosted off-screen at its arranged size, as
    /// <see cref="RequestRender"/> does.</summary>
    public void RequestSnapshot(IUIComponent visual, Action<ImageSource> onReady)
    {
        if (visual == null || onReady == null) return;
        _recordQueue.Enqueue(new SnapshotRequest(visual, null, 0, SnapshotContent.Subtree, Answered(visual, onReady)));
        WakeFor(visual);
    }

    // The answer goes to the loop that asked for it: the visual's instance's, else the one of the thread asking; for one
    // in no tree asked off any loop, the application's, which takes the request.
    private static Action<ImageSource> Answered(IUIComponent visual, Action<ImageSource> onReady)
    {
        var answerOn = visual.Dispatcher ?? IUIContext.OfThisThread?.Dispatcher
                   ?? UIApplication.Current?.Dispatcher;
        return image => answerOn?.Post(() => onReady(image));
    }

    // The dispatcher that takes the request: the visual's instance's, or the application's for one in no tree.
    private static void WakeFor(IUIComponent visual) =>
        (visual.Dispatcher ?? UIApplication.Current?.Dispatcher)?.Request();

    /// <summary>UI-thread API: a snapshot of <paramref name="region"/> of a LIVE element at <paramref name="scale"/>,
    /// unfaded, split as <see cref="RequestSnapshot(IUIComponent, Action{ImageSource})"/> is. An element in no tree has
    /// no place to be read at, and gets null.</summary>
    public void RequestSnapshot(IUIComponent visual, Rect region, double scale, SnapshotContent content,
        Action<ImageSource> onReady)
    {
        if (visual == null || onReady == null) return;
        _recordQueue.Enqueue(new SnapshotRequest(visual, region, scale, content, Answered(visual, onReady)));
        WakeFor(visual);
    }

    /// <summary>Queue a DETACHED visual, split the same way
    /// <see cref="RequestSnapshot(IUIComponent, Action{ImageSource})"/> is. Rendering it synchronously
    /// instead submits and waits on the SHARED VkDevice from whatever thread asked, racing the window's own frame - and
    /// the picture that came back was intermittently wrong.</summary>
    public void RequestRender(IUIComponent visual, Size<double> size, double scale, Color? clearColor, Action<ImageSource> onReady)
    {
        if (visual == null || onReady == null)
        {
            return;
        }

        _detachedQueue.Enqueue((visual, size, scale, clearColor ?? Colors.Transparent, Answered(visual, onReady)));
        WakeFor(visual);
    }

    /// <summary>LOOP-thread half of a snapshot: read each queued live subtree and build its render cache (device-free), then hand the
    /// built cache to the render thread's draw queue. Called by the app loop every frame at a quiescent boundary; a no-op
    /// when nothing is queued.</summary>
    public void RecordPendingSnapshots()
    {
        // ONE request per call, and none at all while a recorded one still awaits its draw: record and draw share the one
        // cache, so recording ahead would overwrite what the render thread is about to draw. A frame apiece is no limit
        // worth having - a bake takes far longer than a frame anyway.
        if (!_drawQueue.IsEmpty)
        {
            return;
        }

        lock (_cacheLock)
        {
            if (_detachedQueue.TryDequeue(out var detached))
            {
                Record(detached.onReady, () =>
                {
                    var built = BuildDetachedCache(detached.visual, detached.size, detached.scale);
                    return (built.Cache, built.Width, built.Height, detached.clear, detached.scale);
                });
                return;
            }

            if (_recordQueue.TryDequeue(out var request))
            {
                Record(request.OnReady, () =>
                {
                    var built = request.Region is { } region
                        ? BuildRegionCache(request.Visual, region, request.Scale, request.Content)
                        : BuildLiveCache(request.Visual);
                    return built == null
                        ? default((RenderCache, uint, uint, Color, double)?)
                        : (built.Value.cache, built.Value.width, built.Value.height, Colors.Transparent, built.Value.scale);
                });
            }
        }
    }

    // Builds one queued request and hands it to the draw queue. Whatever happens, the caller gets an ANSWER: a request
    // that never comes back is not one lost picture - the caller counts it as still in flight and refuses every later
    // one, so a live brush freezes at its last good picture for good.
    private void Record(Action<ImageSource> onReady, Func<(RenderCache Cache, uint Width, uint Height, Color Clear, double Scale)?> build)
    {
        try
        {
            EnsureDevice();
            var built = build();
            if (built == null)
            {
                onReady(null);
                return;
            }

            _drawQueue.Enqueue((built.Value.Cache, built.Value.Width, built.Value.Height, built.Value.Clear,
                built.Value.Scale, onReady));
            RenderSignal.Wake(UIApplication.Current?.Dispatcher);
        }
        catch (Exception ex)
        {
            Log.Logger.Error($"Off-screen snapshot record failed: {ex}");
            onReady(null);
        }
    }

    public bool HasPendingDraws => !_drawQueue.IsEmpty;

    /// <summary>RENDER-thread half of a snapshot: draw each recorded cache into an off-screen RT, read it back and deliver the bitmap on
    /// the UI thread. Called by the render thread (which alone owns the shared VkDevice) at a frame boundary.</summary>
    public void DrawPendingSnapshots()
    {
        while (_drawQueue.TryDequeue(out var request))
        {
            _ = DrawSnapshotAsync(request.cache, request.width, request.height, request.clear, request.scale,
                request.onReady);
        }
    }

    private async Task DrawSnapshotAsync(RenderCache cache, uint width, uint height, Color clear, double scale,
        Action<ImageSource> onReady)
    {
        ImageSource image = null;
        try
        {
            Task<Image> reading;
            lock (_cacheLock)
            {
                reading = DrawOffScreen(cache, width, height, clear);
            }

            // Read already on the desktop; a browser hands the picture over once its thread is let go.
            image = ToBitmap(await reading, width, height, scale);
        }
        catch (Exception ex)
        {
            // Same reason as the record half: the answer is what releases the caller, so a failed draw must still
            // produce one.
            Log.Logger.Error($"Off-screen snapshot draw failed: {ex}");
        }

        try
        {
            onReady(image);
        }
        catch (Exception ex)
        {
            // No one waits for this task: what is thrown here would be heard of nowhere.
            Log.Logger.Error($"What asked for an off-screen snapshot failed on it: {ex}");
        }
    }

    // Records a parallel cache for a live element without reparenting it (flat adorner-style build, projection offset to
    // the element's origin). Device-free; null when it has no visible size.
    private (RenderCache cache, uint width, uint height, double scale)? BuildLiveCache(IUIComponent element)
    {
        if (element == null) return null;
        var size = element.Bounds.Size;
        if (size.Width < 1 || size.Height < 1) return null;

        // Record at the owning root's device-pixel density (physical px), so the snapshot is as crisp as on screen.
        double scale = 1.0;
        bool rooted = false;
        if (element.RootVisual is { } owner) { scale = owner.RenderScale; rooted = true; }
        if (!rooted && UIApplication.Current?.Windows is { } windows)   // DETACHED (e.g. a drag ghost's DragTemplate): use the
        {                                                              // scale of the window UNDER THE CURSOR, so it's crisp on
            var screen = Adamantium.UI.Core.Input.Mouse.ScreenCoordinates;   // the monitor the drag is actually on.
            foreach (var w in windows)
                if (w is IWindow { Renderer: { } r } win)
                {
                    var c = win.PointToClient(screen);
                    if (c.X >= 0 && c.Y >= 0 && c.X <= win.ClientWidth && c.Y <= win.ClientHeight) { scale = r.RenderScale; break; }
                    scale = r.RenderScale;   // fallback to whatever window we have if none contains the cursor
                }
        }

        // In no tree at all, the flat build below would draw nothing - it leaves out whatever has left the tree - so it is
        // hosted off-screen at the size it was arranged to, as a detached render is.
        if (!element.IsAttachedToVisualTree)
        {
            var hosted = BuildDetachedCache(element, size, scale);
            return (hosted.Cache, hosted.Width, hosted.Height, scale);
        }

        var built = BuildSubtreeCache(element, new Rect(size), scale, false, SnapshotContent.Subtree);
        return (built.Cache, built.Width, built.Height, scale);
    }

    // A region of a live element at the scale asked for, unfaded, as much of it as asked for. Null when the region is
    // empty or the element is in no tree: it has no place to be read at.
    private (RenderCache cache, uint width, uint height, double scale)? BuildRegionCache(IUIComponent element, Rect region,
        double scale, SnapshotContent content)
    {
        if (element is not { IsAttachedToVisualTree: true } || !(region.Width > 0) || !(region.Height > 0) ||
            !(scale > 0))
        {
            return null;
        }

        var built = BuildSubtreeCache(element, region, scale, true, content);
        return (built.Cache, built.Width, built.Height, scale);
    }

    // Records a live subtree read-only with the region's corner at the target's origin. A region asked for is in whole
    // pixels - it grows to the pixels it covers, so its bitmap is exactly what the region drew - and unfaded by the
    // element's own opacity; the element's own snapshot keeps the pixels and the fade it has always had.
    private (RenderCache Cache, uint Width, uint Height) BuildSubtreeCache(IUIComponent element, Rect region, double scale,
        bool asked, SnapshotContent content)
    {
        // Flatten the subtree (parent BEFORE children = paint order: parent underneath, children on top).
        var list = new List<IUIComponent>();
        var alone = content != SnapshotContent.Subtree;
        if (alone)
        {
            list.Add(element);
        }
        else
        {
            FlattenSubtree(element, list);
        }

        var wholePixels = asked;

        var width = (uint)Math.Max(1, wholePixels ? Math.Ceiling(region.Width * scale) : region.Width * scale);
        var height = (uint)Math.Max(1, wholePixels ? Math.Ceiling(region.Height * scale) : region.Height * scale);
        var projected = wholePixels
            ? new Size<double>(width / scale, height / scale)
            : new Size<double>(region.Width, region.Height);

        // Project the region's own space (0,0..size) and rebase the subtree so the region's corner sits at the origin
        // (RebaseToOrigin below). Geometry AND the per-unit clip scissors then live in this one 0-based space; offsetting
        // only the projection would leave the scissors in absolute window coords, clamping the whole subtree to the edge.
        var projection = Matrix4x4.CreateOrthoOffCenter<float>(0, (float)projected.Width, 0, (float)projected.Height,
            -100000f, 100000f);

        // readOnly: emit each live component's commands via RenderReadOnly (no IsGeometryValid / RenderDirty touch), so the
        // window's loop is never woken into a concurrent render. The subtree is already valid, so ordinary Render() would
        // no-op - this replays OnRender read-only into the parallel cache. BuildFromComponents + ProcessCommands are both
        // device-free (units hold CPU geometry until DrawToBitmap uploads them), so this whole method is safe off-device.
        var cache = SharedCache();
        cache.BuildFromComponents(list, projection, readOnly: true);
        cache.SetContent(content);
        cache.RebaseToOrigin(element, new Vector2<double>(region.X, region.Y), unfaded: asked, selfUnfaded: asked && alone);
        cache.ProcessCommands(projection, scale);
        return (cache, width, height);
    }

    // In paint order, as the window draws it: a child raised or lowered by ZIndex is so in a snapshot too.
    private static void FlattenSubtree(IUIComponent component, List<IUIComponent> list)
    {
        if (component.Visibility != Visibility.Visible) return;
        list.Add(component);
        var children = new List<IUIComponent>();
        RenderCache.ChildrenInPaintOrder(component, children);
        foreach (var child in children) FlattenSubtree(child, list);
    }

    private Task<Image> DrawOffScreen(RenderCache cache, uint width, uint height, Color clear)
    {
        EnsureDevice();
        var presenter = TargetFor(width, height);

        _device.ClearColor = clear;
        _device.SetRenderTargets(presenter.RenderTarget);
        _device.SetDepthBuffer(presenter.DepthBuffer);
        _device.MSAALevel = presenter.MSAALevel;
        _device.Presenter = presenter;

        var viewport = new Viewport<float>(0, 0, width, height, 0, 1);
        var scissor = new Rectangle<int>(0, 0, (int)width, (int)height);

        // A frame held back for want of room is drawn again at once, its buffers grown.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (!_device.BeginDraw(beforeRenderPass: () => cache.PreRender()))
            {
                cache.DisposeUnits();
                return Task.FromResult<Image>(null);
            }

            _device.SetViewports(viewport);
            _device.SetScissors(scissor);
            cache.Render(_device, scissor);
            _device.EndDraw();
            _device.Submit();
            presenter.Present();      // no-op for the off-screen render-target presenter
            _device.FrameEnded();
            // Its own frame finished: the texture is safe to read back. Not the whole device - that waited out the
            // window's frame on every bake as well, and a page of a hundred patterns held the render thread for seconds.
            _device.WaitForFramesInFlight(ulong.MaxValue);
            if (!_device.FrameWithheld)
            {
                break;
            }
        }

        var drawn = presenter.RenderTarget.ResolveTexture;
        var reading = OperatingSystem.IsBrowser() ? drawn.ToImageAsync() : Task.FromResult(drawn.ToImage());

        // The units go here, on the render thread and behind the wait above - the tree they were built from is gone by the
        // next bake anyway, and freeing them from the RECORD thread instead races the window's own frames. The cache
        // itself is kept: what leaked was never the units, it was the batch rings it owns.
        cache.DisposeUnits();
        return reading;
    }

    private static BitmapSource ToBitmap(Image read, uint width, uint height, double scale)
    {
        if (read == null)
        {
            return null;
        }

        using (read)
        {
            var pixels = new byte[(int)read.TotalSizeInBytes];
            System.Runtime.InteropServices.Marshal.Copy(read.DataPointer, pixels, 0, pixels.Length);
            // The density it was recorded at, so its logical size is the element's.
            var density = scale > 0 ? 1.0 / scale : 1.0;
            return new BitmapSource(width, height, density, density, read.Description.Format, pixels);
        }
    }

    /// <summary>Lets go of the render device and what was drawn with it - a renderer of the scene's, as its output goes; the
    /// next picture asked for makes them again. On the thread that draws.</summary>
    public void Dispose()
    {
        lock (_cacheLock)
        {
            _cache?.DisposeDeviceResources();
            _cache = null;
            _target?.Dispose();
            _target = null;
            lock (_deviceLock)
            {
                if (_device != null)
                {
                    _deviceService.DeviceChangeBegin -= OnDeviceChangeBegin;
                }

                _renderUnitFactory?.Dispose();
                _renderUnitFactory = null;
                _device?.Dispose();
                _device = null;
            }
        }
    }

    /// <summary>The off-screen target, KEPT between bakes and re-made only when the size changes. A fresh render target
    /// (plus its depth buffer) per bake exhausted device memory within a couple of seconds of a source that changes every
    /// frame - and an allocation failure took the bake down mid-flight, which the caller reads as "no answer".</summary>
    private GraphicsPresenter TargetFor(uint width, uint height)
    {
        if (_target != null && _target.Width == width && _target.Height == height)
        {
            return _target;
        }

        _target?.Dispose();
        _target = _device.CreatePresenter(
            new PresentationParameters(PresenterType.RenderTarget, width, height, IntPtr.Zero, MSAALevel.None),
            "VisualRenderer_presenter");
        return _target;
    }
}
