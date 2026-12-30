using System;
using System.Diagnostics;
using Adamantium.Core;
using Adamantium.Graphics.Core;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Diagnostics;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Rendering.Verification;
using Adamantium.Mathematics;

namespace Adamantium.UI.Rendering;

public class ForwardWindowRenderer : WindowRendererBase
{
    private readonly RenderCache _renderCache;
    private volatile FrameVerifier _verifier;
    private double _lastRecordMs;

    public ForwardWindowRenderer(IGraphicsDevice device, IRenderUnitFactory renderUnitFactory) : base(device, renderUnitFactory)
    {
        _renderCache = new RenderCache(DrawingContext, renderUnitFactory) { AskForFrame = RequestFrame };
    }
        
    private void OnClientSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateWindowResources();
    }

    private void UpdateWindowResources()
    {
        IsRendererUpToDate = false;
        InitializeWindowResources();
    }

    protected override void InitializeWindowResources()
    {
        // Viewport/scissor at the render resolution (ClientSize x RenderScale); the projection stays the logical
        // ClientSize, so RenderScale > 1 rasterizes the same layout into a larger target (crisp designer zoom).
        var width = (uint)Math.Round(Window.ClientWidth * RenderScale);
        var height = (uint)Math.Round(Window.ClientHeight * RenderScale);

        // Each set publishes a new box, never written into: the render thread draws the frame in flight with the values it
        // took, and a size written under it changed that frame's scissor halfway through.
        Viewport = new Viewport<float>(0, 0, width, height, 0, 1);
        Scissor = new Rectangle<int>(0, 0, (int)width, (int)height);
        
        Parameters.Width = width;
        Parameters.Height = height;
        base.InitializeWindowResources();
    }
    
    protected override void UnsubscribeFromEvents()
    {
        if (Window == null) return;

        Window.ClientSizeChanged -= OnClientSizeChanged;
        Window.MSAALevelChanged -= OnMSAALevelChanged;
        Window.DpiChanged -= OnDpiChanged;
    }

    protected override void SubscribeToEvents()
    {
        Window.ClientSizeChanged += OnClientSizeChanged;
        Window.MSAALevelChanged += OnMSAALevelChanged;
        Window.DpiChanged += OnDpiChanged;
    }

    // On-screen: render at the window's device-pixel density. ClientSize is logical (DIP); the presenter/viewport are
    // sized ClientSize x RenderScale = physical px while the projection stays logical, so content scales crisply with
    // the monitor. Desktop DPI is uniform (X==Y) so the scalar RenderScale takes the X axis (per-axis is a refinement).
    public override void SetWindow(IWindow window)
    {
        if (window != null) RenderScale = window.DpiScale.X;
        base.SetWindow(window);

        // ...and marks of its OWN. One set shared by every window is why it could not be cleared when a window finished
        // recording - the next one would then re-record nothing (see the comment in RenderCache.ApplyFrame) - and why a
        // mark anywhere woke everyone. The window's root claims the scope, so everything under it routes there by a
        // field read rather than by a search.
        if (window is Core.Controls.UIComponent root)
        {
            _renderCache.Dirty.Retire();   // a window set again: the scope of the one before goes, as in Retarget
            _renderCache.Dirty = new Core.RenderDirtyScope();
            root.ClaimRenderScope(_renderCache.Dirty);
            // A window up already - its device lost, say - has no change left to ask for its first frame here.
            _renderCache.Dirty.MarkStructural();
        }
    }

    // Another window's tree marks into its own scope, so the cache takes a fresh one for it: on the previous root's scope
    // the new tree's edits reached nothing this cache records from, and the old scene went on being replayed.
    public override void Retarget(IWindow window)
    {
        var another = Presenter != null && window != null && !ReferenceEquals(window, Window);
        base.Retarget(window);
        if (!another || window is not Core.Controls.UIComponent root) return;

        DropVerifier();

        _renderCache.Dirty.Retire();
        _renderCache.Dirty = new Core.RenderDirtyScope();
        root.ClaimRenderScope(_renderCache.Dirty);
        _renderCache.Dirty.MarkStructural();
    }

    // The clips were baked in the old scale's pixels and nothing in the tree changed, so the next frame read as clean and
    // replayed them: a designer zoom showed the page clipped at its old size until something forced a walk.
    protected override void OnRenderScaleChanged()
    {
        if (Window != null) _renderCache.Dirty.MarkStructural();
    }

    private void OnDpiChanged(object sender, EventArgs e)
    {
        RenderScale = Window.DpiScale.X;
        UpdateWindowResources();   // resize the presenter/viewport to the new physical size + re-init
    }

    private void OnMSAALevelChanged(object sender, MSAALevelChangedEventArgs e)
    {
        UpdateWindowResources();
    }

    public override void Render(AppTime appTime)
    {
        if (Window == null) return;

        var scissor = Scissor;
        GraphicsDevice.SetViewports(Viewport);
        GraphicsDevice.SetScissors(scissor);
        var t0 = Stopwatch.GetTimestamp();
        _renderCache.Render(GraphicsDevice, scissor);
        RuntimeStats.LastRenderDrawMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        if (_renderCache.Moves)
        {
            RequestFrame();
        }

        // The phases of the draw just timed, taken from the cache that was just drawn - the overlay stages have their own
        // caches and their own numbers, and mixing them is what made the parts stop summing to the whole.
        RuntimeStats.LastDrawSetupMs = _renderCache.DrawSetupMs;
        RuntimeStats.LastDrawPaintMs = _renderCache.DrawPaintMs;
        RuntimeStats.LastDrawMovedMs = _renderCache.DrawMovedMs;
        RuntimeStats.LastDrawOpsMs = _renderCache.DrawOpsMs;
        RuntimeStats.LastDrawWalkMs = _renderCache.DrawWalkMs;
        RuntimeStats.LastDrawReplayed = _renderCache.DrawReplayed;
        RuntimeStats.LastDrawAnimMs = _renderCache.DrawAnimMs;
        RuntimeStats.LastDrawArenaPaintMs = _renderCache.DrawArenaPaintMs;
        RuntimeStats.LastDrawBrushRepaintMs = _renderCache.DrawBrushRepaintMs;

        _verifier?.FrameDrawn(_renderCache);
    }

    public override void PreRender()
    {
        if (Window == null) return;

        // MEASURED: this sweep visits every unit of every group on EVERY frame, replayed ones included. Whether
        // that costs anything is a question a number answers.
        var preRenderStart = Stopwatch.GetTimestamp();
        _renderCache.PreRender();
        RuntimeStats.LastPreRenderMs = Stopwatch.GetElapsedTime(preRenderStart).TotalMilliseconds;
    }

    internal override AwaitedFrames AwaitedFrames => _renderCache.AwaitedFrames;

    // The frame is looked for among those awaited, and the window drawn once it is done.
    public override void NoteHostedFrame() => RenderSignal.Wake(Window?.Dispatcher);

    public override int RecordedFrames => _renderCache.PublishedCount;

    protected override bool DrawsRecordedContent => _renderCache.HasAppliedRecording;

    public override int ChangedFrames => _renderCache.ChangesPublished;

    // DEVICE-FREE record half: walk the tree + component.Render into the packet. No GPU, so it is safe to run
    // at loop level after the whole Update phase (before BeginDraw's fence). ApplyData realizes what this records.
    public override void RecordData()
    {
        if (Window == null) return;
        TrackVerification();
        var t0 = Stopwatch.GetTimestamp();
        _renderCache.RecordFrame(Window);
        RecordTaken();
        _lastRecordMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        RuntimeStats.LastRecordMs = _lastRecordMs;
    }

    // GPU apply half: realize the recorded packet into units + the per-unit transform re-bake. Runs inside
    // BeginDraw (after the fence).
    public override void ApplyData()
    {
        if (Window == null) return;

        var t0 = Stopwatch.GetTimestamp();
        var taken = RecordsTaken;   // read first: every record counted by now was published before the apply drains them
        _renderCache.ApplyFrame();
        RecordsApplied(taken);
        RuntimeStats.LastApplyMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        RuntimeStats.LastRenderBuildMs = _lastRecordMs + RuntimeStats.LastApplyMs;

        if (!_renderCache.NeedsTransformRebake)
        {
            RuntimeStats.LastRenderProcMs = 0;
            return;
        }
        var t1 = Stopwatch.GetTimestamp();
        // The PACKET's projection, not a fresh Window.GetProjectionMatrix(): this half may run on the render thread, where
        // reading the live window races the loop's resize. The recorder captured it with the rest of the frame.
        _renderCache.ProcessCommands(_renderCache.AppliedProjection, RenderScale);
        RuntimeStats.LastRenderProcMs = Stopwatch.GetElapsedTime(t1).TotalMilliseconds;
    }

    private void TrackVerification()
    {
        var settings = FrameVerification.Active;
        if (settings != null && _verifier == null)
        {
            _verifier = new FrameVerifier(settings, Window);
            _renderCache.Observer = _verifier;
        }
        else if (settings == null)
        {
            DropVerifier();
        }
    }

    private void DropVerifier()
    {
        _renderCache.Observer = null;
        _verifier = null;
    }

    // Inline record+apply, unchanged externally: the headless designer's one-shot render and a single-threaded BeginDraw
    // both go through here. Otherwise RecordData runs at loop level and BeginDraw calls ApplyData only.
    public override void PrepareData()
    {
        RecordData();
        ApplyData();
    }

    // Headless designer: each render is a fresh tree (new RenderIds), so drop the cached units between renders instead
    // of relying on attachment-based reconciliation. Caller must ensure the GPU is idle first (the designer waits).
    public override void ResetCache() => _renderCache.DisposeUnits();

    // Free this window's GPU resources on close: all the render cache holds first, then the presenter
    // (swapchain) via the base. The owning render device is disposed by WindowRenderService.UnloadContent after this.
    public override void Dispose()
    {
        DropVerifier();
        _renderCache.DisposeDeviceResources();
        _renderCache.Dirty.Retire();   // ...and this window's marks: nobody records from them now
        base.Dispose();
    }

    private void RenderComponent(IUIComponent component)
    {
        if (component.Visibility != Visibility.Visible) return;

        //if (!DrawingContext.GetContainerForComponent(component, out var renderContainer)) return;

        // if (component.ClipToBounds)
        // {
        //     var clipRect = new Rect2D();
        //     clipRect.Offset = new Offset2D();
        //     clipRect.Offset.X = (int)component.ClipRectangle.X;
        //     clipRect.Offset.Y = (int)component.ClipRectangle.Y;
        //     clipRect.Extent = new Extent2D();
        //     clipRect.Extent.Width = (uint)component.ClipRectangle.Width;
        //     clipRect.Extent.Height = (uint)component.ClipRectangle.Height;
        //
        //     GraphicsDevice.SetScissors(clipRect);
        // }
        // else
        {
            GraphicsDevice.SetScissors(Scissor);
        }
        
        //renderContainer.Draw(GraphicsDevice, component, ProjectionMatrix);
    }
}