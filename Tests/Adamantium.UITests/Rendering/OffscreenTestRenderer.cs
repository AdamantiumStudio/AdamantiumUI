using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Rendering;
using Adamantium.Vulkan.Core;

namespace Adamantium.UITests.Rendering;

// Drives the production RenderCache into a texture copied out for pixel tests, via a headless swapchain where available,
// else an offscreen render target.
internal sealed class OffscreenTestRenderer : IDisposable
{
    // An off-screen render is a ONE-SHOT: there is no next frame for asynchronously rasterized glyphs to appear in, so
    // this path fills them inline - the same rule a RenderTargetBitmap bake follows (see VisualRenderer).
    static OffscreenTestRenderer() => Adamantium.Graphics.Fonts.FontAtlasStore.SynchronousFill = true;

    private readonly IGraphicsDevice _device;
    private readonly IRenderUnitFactory _renderUnitFactory;
    private readonly RenderCache _renderCache;
    private readonly RenderCache _adornerCache;
    private GraphicsPresenter _presenter;
    private PresenterType _presenterKind;
    private Viewport _viewport;
    private Rect2D _scissor;

    public OffscreenTestRenderer(IGraphicsDevice device, IRenderUnitFactory renderUnitFactory, uint width, uint height,
        MSAALevel msaa = MSAALevel.None)
    {
        _device = device;
        _renderUnitFactory = renderUnitFactory;
        _renderCache = new RenderCache(new DrawingContext(), renderUnitFactory);
        _adornerCache = new RenderCache(new DrawingContext(), renderUnitFactory);
        CreatePresenter(width, height, msaa);
    }

    /// <summary>The marks this renderer's content records from - its root's instance's, once a frame has claimed them.
    /// </summary>
    public RenderMarks Marks => _renderCache.Dirty.Marks;

    // The root is drawn as a window's is: of an instance, and its tree marking into this cache's scope.
    private void Claim(IRootVisualComponent root)
    {
        if (root is not Adamantium.UI.Core.Controls.UIComponent element || ReferenceEquals(element.RenderScope, _renderCache.Dirty))
        {
            return;
        }

        TreeLoop.Of(element);
        TreeLoop.GiveInstance(element, element.Dispatcher);
        element.ClaimRenderScope(_renderCache.Dirty);
        // Another tree than the one recorded, whose marks reached no scope: the whole of it, as a retargeted window.
        _renderCache.Dirty.MarkStructural();
    }

    /// <summary>Color the target is cleared to before drawing. Default transparent.</summary>
    public Color ClearColor { get; set; } = Colors.Transparent;

    /// <summary>Framework tooling overlays (selection frames etc.) drawn ON TOP of the content in the same frame.
    /// Set from an <c>AdornerLayer.Adorners</c>; null/empty draws nothing.</summary>
    public IReadOnlyList<IUIComponent> Adorners { get; set; }

    public GraphicsPresenter Presenter => _presenter;

    /// <summary>The content cache this harness drives - for asserting HOW a frame was drawn (replayed vs walked), not
    /// just what it looks like.</summary>
    public RenderCache Cache => _renderCache;

    /// <summary>The rendered frame - read this back or <see cref="Save"/> it.</summary>
    public IRenderTarget RenderTarget => _presenter.RenderTarget;

    /// <summary>Which presenter was actually chosen (Headless where the extension exists, else RenderTarget).</summary>
    public PresenterType PresenterKind => _presenterKind;

    private void CreatePresenter(uint width, uint height, MSAALevel msaa)
    {
        _presenterKind = HeadlessSurfaceAvailable() ? PresenterType.Headless : PresenterType.RenderTarget;
        var parameters = new PresentationParameters(_presenterKind, width, height, IntPtr.Zero, msaa);
        _presenter = GraphicsPresenter.Create(_device, parameters, "Offscreen_presenter");
        UpdateViewportScissor(width, height);
    }

    private bool HeadlessSurfaceAvailable() =>
        _device.MainDevice.VulkanInstance.IsExtensionEnabled(Constants.VK_EXT_HEADLESS_SURFACE_EXTENSION_NAME);

    private void UpdateViewportScissor(uint width, uint height)
    {
        _viewport = new Viewport { Width = width, Height = height, MinDepth = 0, MaxDepth = 1 };
        _scissor = new Rect2D { Offset = new Offset2D(), Extent = new Extent2D { Width = width, Height = height } };
    }

    /// <summary>Renders a clean frame without rebuilding, replaying the recorded op stream as an idle window does.</summary>
    public bool RenderAgain(IRootVisualComponent root)
    {
        Claim(root);
        var projection = root.GetProjectionMatrix();
        _renderCache.ApplyFrame();   // nothing recorded: a clean frame, as an idle window applies it
        if (_renderCache.NeedsTransformRebake)
        {
            _renderCache.ProcessCommands(projection, 1.0);
        }

        return Present();
    }

    /// <summary>Renders one frame of <paramref name="root"/>; false if it could not begin. The GPU is idle on return, so
    /// the target can be read back.</summary>
    public bool RenderFrame(IRootVisualComponent root)
    {
        Claim(root);
        // A frame runs what was posted to its instance's loop first, as the loop's own frame does.
        (root as FundamentalUIComponent)?.Dispatcher?.Loop.Drain();
        var projection = root.GetProjectionMatrix();
        _renderCache.BuildFromVisualTree(root);
        if (_renderCache.NeedsTransformRebake)   // as the window renderer decides it
        {
            _renderCache.ProcessCommands(projection, 1.0);   // offscreen test renderer is 1:1 (no designer zoom)
        }

        // Tooling overlays (selection frames) are a SECOND stage built from a flat list, rendered after the content
        // in the same frame so they sit on top. They share the projection and target; only the draw order differs.
        var adorners = Adorners;
        var hasAdorners = adorners is { Count: > 0 };
        if (hasAdorners)
        {
            _adornerCache.BuildFromComponents(adorners, projection);
            _adornerCache.ProcessCommands(projection, 1.0);
        }

        return Present();
    }

    // The GPU half of a frame, shared by the rebuilding and the clean path.
    private bool Present()
    {
        var adorners = Adorners;
        var hasAdorners = adorners is { Count: > 0 };

        _device.ClearColor = ClearColor;
        _device.SetRenderTargets(_presenter.RenderTarget);
        _device.SetDepthBuffer(_presenter.DepthBuffer);
        _device.MSAALevel = _presenter.MSAALevel;
        _device.Presenter = _presenter;

        // Out-of-render-pass work recorded BEFORE the render pass begins (the same hook the WindowRenderService uses):
        // the GPU stroke expander dispatches its compute here to fill the vertex buffer. Both content and adorner
        // stages dispatch their compute here.
        if (!_device.BeginDraw(beforeRenderPass: _ =>
            {
                _renderCache.PreRender();
                if (hasAdorners) _adornerCache.PreRender();
            })) return false;

        _device.SetViewports(_viewport);
        _device.SetScissors(_scissor);
        _renderCache.Render(_device, _scissor);                    // content
        if (hasAdorners) 
            _adornerCache.Render(_device, _scissor);  // tooling overlays, on top

        _device.EndDraw();
        _device.Submit();
        _presenter.Present();      // no-op for both off-screen presenters
        _device.FrameEnded();

        _device.DeviceWaitIdle();  // ensure the frame is finished before it is copied out
        return true;
    }

    /// <summary>Saves the last rendered frame to disk. Reads the resolve texture, not the render target itself:
    /// with MSAA the render target is a multisampled image (not linearly readable); its resolved single-sample copy
    /// is what the render pass produces. With MSAA off ResolveTexture == the render target, so this is correct too.</summary>
    public void Save(string path, ImageFileType fileType) => _presenter.RenderTarget.ResolveTexture.Save(path, fileType);

    /// <summary>Writes the last rendered frame's RAW pixels (native B8G8R8A8, no PNG encode) to <paramref name="path"/>.</summary>
    public void SaveRaw(string path) => _presenter.RenderTarget.ResolveTexture.SaveRaw(path);

    public void Dispose()
    {
        _renderCache.DisposeUnits();
        _adornerCache.DisposeUnits();
        _renderCache.DisposeDeviceResources();
        _adornerCache.DisposeDeviceResources();
        (_renderUnitFactory as IDisposable)?.Dispose();
        _presenter?.Dispose();

        // Everything above only RETIRES its GPU resources; they are freed when a wrapper begins another frame, and this
        // harness has just stopped drawing. Reclaim here, or each test's target lives until the process ends.
        GpuTestDevice.Reclaim();
    }
}
