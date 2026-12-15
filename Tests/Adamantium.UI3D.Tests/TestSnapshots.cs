using System;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Core.Rendering;
using SurfaceFormat = Adamantium.Imaging.SurfaceFormat;

namespace Adamantium.UI3D.Tests;

/// <summary>The overlay's pictures with no card to draw them: a blank one, as big as the element at its root's scale,
/// handed back at once.</summary>
internal sealed class TestSnapshots : IVisualRenderer
{
    public int Taken { get; private set; }

    public void RequestSnapshot(IUIComponent visual, Action<ImageSource> onReady)
    {
        Taken++;
        var scale = visual.RootVisual?.RenderScale ?? 1;
        var width = (uint)Math.Round(visual.RenderSize.Width * scale);
        var height = (uint)Math.Round(visual.RenderSize.Height * scale);
        onReady(new BitmapSource(width, height, 1 / scale, 1 / scale, SurfaceFormat.B8G8R8A8.UNorm,
            new byte[width * height * 4]));
    }

    public ImageSource Render(IUIComponent visual, Size<double> size, double scale = 1, Color? clearColor = null) =>
        throw new NotSupportedException();

    public ImageSource Render(string aumlText, Size<double> size, double scale = 1, Color? clearColor = null) =>
        throw new NotSupportedException();

    public ImageSource Render(IUIComponent visual, double scale = 1, Color? clearColor = null) =>
        throw new NotSupportedException();

    public ImageSource Render(string aumlText, double scale = 1, Color? clearColor = null) =>
        throw new NotSupportedException();

    public void RequestSnapshot(IUIComponent visual, Rect region, double scale, SnapshotContent content,
        Action<ImageSource> onReady) => throw new NotSupportedException();

    public void RequestRender(IUIComponent visual, Size<double> size, double scale, Color? clearColor,
        Action<ImageSource> onReady) => throw new NotSupportedException();

    public void RecordPendingSnapshots()
    {
    }

    public void DrawPendingSnapshots()
    {
    }

    public bool HasPendingDraws => false;
}
