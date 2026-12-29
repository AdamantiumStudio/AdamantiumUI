using System;
using System.Threading;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Graphics;

namespace Adamantium.XamlTests;

/// <summary>The renderer of a window that has not shown a frame yet: only asked whether it has.</summary>
internal sealed class UndrawnRenderer : IWindowRenderer
{
    public IDrawingContext DrawingContext => null;
    public bool IsRendererUpToDate => true;
    public bool FirstFrameProcessed => false;
    public long PresentedFrames => 0;
    public bool HasPresentedContent => false;
    public int RecordedFrames => 0;
    public int ChangedFrames => 0;
    public long FrameRequests => 0;
    public double RenderScale { get; set; } = 1.0;
    public GraphicsPresenter Presenter => null;

    public void InvalidatePresenter() { }
    public void RequestFrame() { }
    public void RequestScreenshot(Action<Adamantium.UI.Core.Media.Imaging.BitmapSource> onReady) { }
    public void ResizePresenterToWindow() { }
    public void Dispose() { }
    public void SetWindow(IWindow window) => throw new NotSupportedException();
    public void Retarget(IWindow window) => throw new NotSupportedException();
    public void Render(AppTime appTime) => throw new NotSupportedException();
    public void PreRender() => throw new NotSupportedException();
    public void PrepareData() => throw new NotSupportedException();
    public void RecordData() => throw new NotSupportedException();
    public void ApplyData() => throw new NotSupportedException();
    public void ResetCache() => throw new NotSupportedException();
    public void OnFrameEnded() => throw new NotSupportedException();
    public void Present() => throw new NotSupportedException();
    public void ResizePresenter(PresentationParameters parameters) => throw new NotSupportedException();
    public void ResizePresenter(uint width, uint height) => throw new NotSupportedException();
}
