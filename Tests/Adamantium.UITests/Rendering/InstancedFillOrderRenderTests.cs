using System.Runtime.InteropServices;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.TypeParsers;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

// Two shapes of one form share a mesh and are drawn as instances of it - but each where it stands among the rest: a
// shape drawn over something must not be drawn under it because one of its form was drawn earlier. The arrow of the
// frame chosen in a call stack, a few lines above the stop, took the stop's arrow under the breakpoint it stood on.
[TestFixture]
[Category("Gpu")]
public class InstancedFillOrderRenderTests
{
    private const int Dim = 96;
    private const string Arrow = "M0,6 L10,6 L10,0 L20,10 L10,20 L10,14 L0,14 Z";

    private static TestControl Placed(Rect bounds) =>
        new() { Bounds = bounds, RenderSize = new Size<double>(bounds.Width, bounds.Height) };

    private static Color Pixel(OffscreenTestRenderer renderer, int x, int y)
    {
        using var img = renderer.RenderTarget.ResolveTexture.ToImage();
        var bytes = new byte[(int)img.TotalSizeInBytes];
        Marshal.Copy(img.DataPointer, bytes, 0, bytes.Length);
        var at = (y * Dim + x) * 4;
        return new Color(bytes[at + 2], bytes[at + 1], bytes[at]);
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public void AShapeOfAFormDrawnBefore_LeavesTheNextOfItsFormOverWhatItCovers(bool addedLater, bool pastItsBox)
    {
        var device = GpuTestDevice.Device;
        using var renderer = new OffscreenTestRenderer(device, new RenderUnitFactory(device, new DeviceResourceFactory(device)), Dim, Dim)
        {
            ClearColor = Colors.Black
        };

        var first = new GeometryParser().Parse(Arrow);
        var second = new GeometryParser().Parse(Arrow);
        var under = Matrix4x4.CreateTranslation<float>(50, 50, 0);
        // A shape of another form between them - a breakpoint's dot under the stop's arrow.
        var dot = new EllipseGeometry(new Rect(46, 46, 28, 28));
        var stage = Placed(new Rect(0, 0, Dim, Dim));
        // Past its box: an element of no size of its own, drawing where it stands - what it draws is what counts.
        var marks = Placed(pastItsBox ? new Rect(0, 0, 0, 0) : new Rect(0, 0, Dim, Dim));
        stage.Add(marks);

        void Draw(bool withFirst) => marks.RenderAction = s =>
        {
            if (withFirst)
                s.DrawGeometry(Brushes.Lime, first);
            s.DrawGeometry(Brushes.Red, dot);
            s.DrawGeometry(Brushes.Yellow, second, null, under);
        };

        var root = new VisualRoot(stage, Dim, Dim);
        Draw(!addedLater);
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();
        if (addedLater)
        {
            Draw(true);
            marks.Invalidate();
            Assert.That(renderer.RenderFrame(root), Is.True);
            TreeLoop.MarksOf(root).Clear();
        }

        var over = Pixel(renderer, 50 + 12, 50 + 10);
        var away = Pixel(renderer, 12, 10);
        Assert.Multiple(() =>
        {
            Assert.That(over, Is.EqualTo(new Color(255, 255, 0)), "the second arrow over the dot it was drawn after");
            Assert.That(away.G, Is.GreaterThan(200), $"the first arrow where it was drawn: {away}");
        });
    }

    // The outlines of a run of shapes are drawn after all their fills: one lying under a later shape stays under it.
    [TestCase(false)]
    [TestCase(true)]
    public void AnOutline_LiesUnderTheShapeDrawnOverIt(bool gradient)
    {
        var device = GpuTestDevice.Device;
        using var renderer = new OffscreenTestRenderer(device,
            new RenderUnitFactory(device, new DeviceResourceFactory(device)), Dim, Dim)
        {
            ClearColor = Colors.Black
        };

        var outlined = new GeometryParser().Parse("M 10,10 L 60,10 L 60,60 L 10,60 Z");
        var over = new GeometryParser().Parse("M 30,30 L 90,30 L 90,90 L 30,90 Z");
        Brush fill = gradient
            ? new LinearGradientBrush([new GradientStop(Colors.Blue, 0), new GradientStop(Colors.Blue, 1)])
            : Brushes.Blue;
        var stage = Placed(new Rect(0, 0, Dim, Dim));
        stage.RenderAction = s =>
        {
            s.DrawGeometry(Brushes.Red, outlined, new Pen(Brushes.Yellow, 6));
            s.DrawGeometry(fill, over);
        };

        var root = new VisualRoot(stage, Dim, Dim);
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();

        Assert.Multiple(() =>
        {
            Assert.That(Pixel(renderer, 60, 45), Is.EqualTo(new Color(0, 0, 255)), "the later shape over the outline");
            Assert.That(Pixel(renderer, 60, 20), Is.EqualTo(new Color(255, 255, 0)),
                "the outline where nothing covers it");
        });
    }

    // A sharp corner's outline reaches several thicknesses past the shape: there too it lies under what comes later.
    [Test]
    public void AnOutlinesSharpPoint_LiesUnderTheShapeDrawnOverIt()
    {
        var device = GpuTestDevice.Device;
        using var renderer = new OffscreenTestRenderer(device,
            new RenderUnitFactory(device, new DeviceResourceFactory(device)), Dim, Dim)
        {
            ClearColor = Colors.Black
        };

        // Its point is at 50, its outline's some 15 further.
        var pointed = new GeometryParser().Parse("M 10,40 L 50,48 L 10,56 Z");
        var over = new GeometryParser().Parse("M 58,30 L 90,30 L 90,66 L 58,66 Z");
        var stage = Placed(new Rect(0, 0, Dim, Dim));
        void Draw(bool withOver) => stage.RenderAction = s =>
        {
            s.DrawGeometry(Brushes.Red, pointed, new Pen(Brushes.Yellow, 6));
            if (withOver)
                s.DrawGeometry(Brushes.Blue, over);
        };

        var root = new VisualRoot(stage, Dim, Dim);
        Draw(false);
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();
        var bare = Pixel(renderer, 60, 48);
        Draw(true);
        stage.Invalidate();
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();

        Assert.Multiple(() =>
        {
            Assert.That(bare.R, Is.GreaterThan(200), $"the outline reaches there: {bare}");
            Assert.That(Pixel(renderer, 60, 48), Is.EqualTo(new Color(0, 0, 255)));
        });
    }
}
