using System.Collections.Generic;
using System.Runtime.InteropServices;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Rendering;
using Adamantium.UI.Rendering.Retained;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

// A stroke's brush is painted along the GPU ribbon - a pattern, noise, a gradient laid over the shape's bounds or along
// the line - and its trim window paints nothing when it holds nothing.
[TestFixture]
[Category("Gpu")]
public class StrokeBrushRenderTests
{
    private const int Dim = 240;

    // An open U: across the top, down the right, back along the bottom - so the line's end lies where the bounds start.
    private static StreamGeometry OpenU()
    {
        var g = new StreamGeometry();
        g.Open().BeginFigure(new Vector2<double>(40, 40), false, false).PolylineLineTo(
            [new Vector2<double>(200, 40), new Vector2<double>(200, 200), new Vector2<double>(40, 200)], true);
        return g;
    }

    // A stroke over the same ground twice: a line out and straight back across itself - a cross.
    private static StreamGeometry Cross()
    {
        var g = new StreamGeometry();
        g.Open().BeginFigure(new Vector2<double>(40, 40), false, false).PolylineLineTo(
            [new Vector2<double>(200, 200), new Vector2<double>(200, 40), new Vector2<double>(40, 200)], true);
        return g;
    }

    private static byte[] Render(Pen pen, StreamGeometry geometry = null, IResourceFactory resources = null)
    {
        geometry ??= OpenU();
        return Render(s => s.DrawGeometry(null, geometry, pen), resources);
    }

    private static byte[] Render(System.Action<IDrawingSession> draw, IResourceFactory resources = null)
    {
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, resources ?? new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(device, factory, Dim, Dim) { ClearColor = Colors.Transparent };

        var content = new TestControl { RenderAction = draw };
        content.Bounds = new Rect(0, 0, Dim, Dim);
        content.RenderSize = new Size<double>(Dim, Dim);

        var root = new VisualRoot(content, Dim, Dim);
        Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");
        TreeLoop.MarksOf(root).Clear();

        using var img = renderer.RenderTarget.ResolveTexture.ToImage();
        var bytes = new byte[(int)img.TotalSizeInBytes];
        Marshal.Copy(img.DataPointer, bytes, 0, bytes.Length);
        return bytes;
    }

    private static int Lit(byte[] pixels)
    {
        var count = 0;
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] > 0) count++;
        }

        return count;
    }

    private static (int R, int B, int A) At(byte[] pixels, int x, int y)
    {
        var o = (y * Dim + x) * 4;
        return (pixels[o + 2], pixels[o], pixels[o + 3]);   // the target is BGRA
    }

    private static GradientStopCollection RedToBlue() =>
        new([new GradientStop(new Color(255, 0, 0), 0), new GradientStop(new Color(0, 0, 255), 1)]);

    [TestCase(0.5, 0.5)]
    [TestCase(0.7, 0.3)]
    public void AnEmptyTrimWindow_DrawsNothing(double trimStart, double trimEnd)
    {
        // A progress ring at nought: round ends on a window that holds nothing must not leave a dot behind.
        var pen = new Pen(Brushes.White, 12, startLineCap: PenLineCap.ConvexRound, endLineCap: PenLineCap.ConvexRound,
            trimStart: trimStart, trimEnd: trimEnd);

        Assert.That(Lit(Render(pen)), Is.Zero);
    }

    [TestCase(PenBrushMapping.Bounds)]
    [TestCase(PenBrushMapping.Along)]
    public void APatternStroke_IsPainted(PenBrushMapping mapping)
    {
        var brush = new PatternBrush { Color1 = Colors.White, Color2 = Colors.White, CellSize = 4 };
        var pixels = Render(new Pen(brush, 12) { BrushMapping = mapping });

        Assert.That(At(pixels, 120, 40).A, Is.EqualTo(255), "on the line");
    }

    [Test]
    public void ANoiseStroke_IsPainted()
    {
        var brush = new NoiseBrush { Color1 = Colors.White, Color2 = Colors.White };
        var pixels = Render(new Pen(brush, 12));

        Assert.That(At(pixels, 200, 120).A, Is.EqualTo(255), "on the line");
    }

    private static StreamGeometry SquareAsALine()
    {
        var g = new StreamGeometry();
        g.Open().BeginFigure(new Vector2<double>(40, 40), true, true).PolylineLineTo(
            [new Vector2<double>(200, 40), new Vector2<double>(200, 200), new Vector2<double>(40, 200)], true);
        return g;
    }

    private static int DifferentPixels(byte[] a, byte[] b, int tolerance)
    {
        var count = 0;
        for (var i = 0; i < a.Length; i += 4)
        {
            for (var c = 0; c < 4; c++)
            {
                if (System.Math.Abs(a[i + c] - b[i + c]) <= tolerance) continue;
                count++;
                break;
            }
        }

        return count;
    }

    private static int ColorsAlongTheTop(byte[] pixels)
    {
        var colors = new HashSet<(int, int, int)>();
        for (var x = 40; x < 200; x++) colors.Add(At(pixels, x, 40));
        return colors.Count;
    }

    [Test]
    public void AFractalStroke_IsTheSamePictureAsTheSquaresOwn(
        [Values] FractalFormula formula, [Values] FractalType type, [Values(1.0, 0.5)] double opacity)
    {
        FractalBrush Fractal() => new()
        {
            Formula = formula, Fractal = type, Zoom = 0.7, Iterations = 40, Center = new Vector2<double>(0.1, -0.2),
            C = new Vector2<double>(-0.7, 0.27), Power = 3,
            Color1 = Colors.Red, Color2 = Colors.Yellow, Opacity = opacity,
        };

        var own = Render(s => s.DrawRectangle(null, new Rect(40, 40, 160, 160), new Pen(Fractal(), 12)));
        var line = Render(new Pen(Fractal(), 12), SquareAsALine());

        Assert.Multiple(() =>
        {
            Assert.That(Lit(line), Is.EqualTo(Lit(own)).Within(60), "the same frame");
            // A fractal's color jumps from pixel to pixel at its edge, where a point's last digits decide it.
            Assert.That(DifferentPixels(line, own, 6), Is.LessThan(Lit(own) / 50));
        });
    }

    [TestCase(PenBrushMapping.Bounds)]
    [TestCase(PenBrushMapping.Along)]
    public void AFractalStroke_ShowsAFractal_NotOneColor(PenBrushMapping mapping)
    {
        var brush = new FractalBrush { Formula = FractalFormula.Newton, Zoom = 0.7, Iterations = 40 };
        var pixels = Render(new Pen(brush, 12) { BrushMapping = mapping });

        Assert.That(ColorsAlongTheTop(pixels), Is.GreaterThan(20));
    }

    [Test]
    public void ATranslucentFractalCross_DoesNotShowItsCrossing()
    {
        var pixels = Render(new Pen(new FractalBrush
        {
            Formula = FractalFormula.Newton, Color1 = new Color(255, 0, 0, 128), Color2 = new Color(0, 0, 255, 128),
        }, 12), Cross());

        Assert.Multiple(() =>
        {
            Assert.That(At(pixels, 80, 80).A, Is.EqualTo(128).Within(2), "the arm");
            Assert.That(At(pixels, 120, 120).A, Is.EqualTo(128).Within(2), "the crossing is as the arm");
        });
    }

    [Test]
    public void AFractalFill_FillsAnyShape_AsItFillsARectangle(
        [Values] FractalFormula formula, [Values] FractalType type, [Values(1.0, 0.5)] double opacity)
    {
        FractalBrush Fractal() => new()
        {
            Formula = formula, Fractal = type, Zoom = 0.7, Iterations = 40, Center = new Vector2<double>(0.1, -0.2),
            C = new Vector2<double>(-0.7, 0.27), Power = 3,
            Color1 = Colors.Red, Color2 = Colors.Yellow, Opacity = opacity,
        };

        var own = Render(s => s.DrawRectangle(Fractal(), new Rect(40, 40, 160, 160)));
        var path = Render(s => s.DrawGeometry(Fractal(), SquareAsALine()));

        Assert.That(DifferentPixels(path, own, 6), Is.LessThan(Lit(own) / 50));
    }

    [Test]
    public void AFractalFill_FromTriangles_IsTheSamePicture([Values] FractalFormula formula)
    {
        FractalBrush Fractal() => new()
        {
            Formula = formula, Zoom = 0.7, Iterations = 40, Color1 = Colors.Red, Color2 = Colors.Yellow,
        };

        var own = Render(s => s.DrawRectangle(Fractal(), new Rect(40, 40, 160, 160)));
        var curves = InstancedFillCollector.CurvesEnabled;
        InstancedFillCollector.CurvesEnabled = false;
        try
        {
            var mesh = Render(s => s.DrawGeometry(Fractal(), SquareAsALine()));

            // Its fringe is one flat color round the edge.
            Assert.That(DifferentPixels(mesh, own, 6), Is.LessThan(Lit(own) / 20));
        }
        finally
        {
            InstancedFillCollector.CurvesEnabled = curves;
        }
    }

    [Test]
    public void AGradientAlongTheLine_RunsFromItsStartToItsEnd()
    {
        // Left to right over the bounds; from the first point to the last along the line. Near the line's END, at the
        // bottom left, the two disagree: red over the bounds, blue along the line.
        LinearGradientBrush Horizontal() => new(RedToBlue())
        {
            StartPoint = new Vector2<double>(0, 0),
            EndPoint = new Vector2<double>(1, 0),
        };

        var overBounds = At(Render(new Pen(Horizontal(), 12)), 50, 200);
        var along = At(Render(new Pen(Horizontal(), 12) { BrushMapping = PenBrushMapping.Along }), 50, 200);

        Assert.Multiple(() =>
        {
            Assert.That(overBounds.R, Is.GreaterThan(overBounds.B), "over the bounds the left edge is the start");
            Assert.That(along.B, Is.GreaterThan(along.R), "along the line the bottom left is the end");
        });
    }

    [Test]
    public void AStrokeOfALayer_ShowsThatLayer()
    {
        const int side = 16;
        static byte[] Flat(byte r, byte g, byte b)
        {
            var pixels = new byte[side * side * 4];
            for (var i = 0; i < pixels.Length; i += 4)
            {
                pixels[i] = b;
                pixels[i + 1] = g;
                pixels[i + 2] = r;
                pixels[i + 3] = 255;
            }

            return pixels;
        }

        using var atlas = new TextureArrayImage(side, side, 8, SurfaceFormat.B8G8R8A8.UNorm);
        var red = atlas.TakeLayer();
        var green = atlas.TakeLayer();
        atlas.Write(red, Flat(255, 0, 0));
        atlas.Write(green, Flat(0, 255, 0));

        var pixels = Render(new Pen(new ImageBrush { Source = green }, 12), resources: new DeviceResourceFactory(GpuTestDevice.Device));
        var o = (40 * Dim + 120) * 4;

        Assert.That((pixels[o + 2], pixels[o + 1], pixels[o]), Is.EqualTo(((byte)0, (byte)255, (byte)0)), "the second layer, on the line");
    }

    [Test]
    public void ATranslucentCross_InOnePass_ShowsItsCrossing_InTwo_DoesNot()
    {
        // Half-alpha white: the crossing is laid on twice in one pass and comes out more opaque than the arms; two
        // passes paint every pixel once, so the crossing matches them.
        var brush = new SolidColorBrush(new Color(255, 255, 255, 128));
        var blend = Render(new Pen(brush, 12) { Overlap = PenOverlap.Blend }, Cross());
        var union = Render(new Pen(brush, 12) { Overlap = PenOverlap.Union }, Cross());

        Assert.Multiple(() =>
        {
            Assert.That(At(blend, 120, 120).A, Is.GreaterThan(At(blend, 80, 80).A + 20), "one pass: the crossing is denser");
            Assert.That(At(union, 120, 120).A, Is.EqualTo(At(union, 80, 80).A).Within(2), "two passes: the crossing is as the arm");
        });
    }

    [Test]
    public void APictureStroke_TakesOnePass_WhenThePenSaysSo()
    {
        // A picture is never known to be opaque, so by the brush it takes two passes; told one, its crossing is laid on twice.
        using var atlas = new TextureArrayImage(16, 16, 1, SurfaceFormat.B8G8R8A8.UNorm);
        var layer = atlas.TakeLayer();
        var half = new byte[16 * 16 * 4];
        for (var i = 0; i < half.Length; i += 4) { half[i] = 128; half[i + 1] = 128; half[i + 2] = 128; half[i + 3] = 128; }
        atlas.Write(layer, half);
        var resources = new DeviceResourceFactory(GpuTestDevice.Device);

        var auto = Render(new Pen(new ImageBrush { Source = layer }, 12), Cross(), resources);
        var blend = Render(new Pen(new ImageBrush { Source = layer }, 12) { Overlap = PenOverlap.Blend }, Cross(), resources);

        Assert.Multiple(() =>
        {
            Assert.That(At(auto, 80, 80).A, Is.GreaterThan(100), "the arm is painted");
            Assert.That(At(auto, 120, 120).A, Is.EqualTo(At(auto, 80, 80).A).Within(2), "by the brush: two passes");
            Assert.That(At(blend, 120, 120).A, Is.GreaterThan(At(blend, 80, 80).A + 20), "one pass");
        });
    }

    [Test]
    public void ALayerGivenBack_PaintsNothing()
    {
        // Given back, the layer may be taken and written by someone else: a stroke still naming it must not show theirs.
        using var atlas = new TextureArrayImage(16, 16, 4, SurfaceFormat.B8G8R8A8.UNorm);
        var layer = atlas.TakeLayer();
        var white = new byte[16 * 16 * 4];
        System.Array.Fill(white, (byte)255);
        atlas.Write(layer, white);
        atlas.ReleaseLayer(layer);

        var pixels = Render(new Pen(new ImageBrush { Source = layer }, 12), resources: new DeviceResourceFactory(GpuTestDevice.Device));

        Assert.That(Lit(pixels), Is.Zero);
    }

    [Test]
    public void AShapesStrokeProperties_ReachItsPen()
    {
        var shape = new Adamantium.UI.Controls.Shapes.Rectangle
        {
            Stroke = Brushes.White,
            StrokeThickness = 2,
            StrokeOverlap = PenOverlap.Blend,
            StrokeBrushMapping = PenBrushMapping.Along,
        };

        var pen = shape.GetPen();

        Assert.Multiple(() =>
        {
            Assert.That(pen.Overlap, Is.EqualTo(PenOverlap.Blend));
            Assert.That(pen.BrushMapping, Is.EqualTo(PenBrushMapping.Along));
        });
    }

    // The unit factory needs one, but nothing here draws a texture or text.
    private sealed class StubResourceFactory : Adamantium.UI.Core.Graphics.IResourceFactory
    {
        public uint MaxTextureDimension => uint.MaxValue;
        public uint MaxTextureArrayLayers => uint.MaxValue;

        public Adamantium.Graphics.Core.ITexture CreateTexture(Adamantium.Graphics.Core.TextureDescription description, byte[] pixelData) => throw new System.NotSupportedException();
        public Adamantium.Graphics.Core.ITexture CreateTextureArray(Adamantium.Graphics.Core.TextureDescription description, System.Collections.Generic.IReadOnlyList<byte[]> layers) => throw new System.NotSupportedException();
        public Adamantium.Graphics.Core.ITexture ImportSharedSurface(Adamantium.Graphics.Core.SharedSurfaceDescriptor descriptor) => throw new System.NotSupportedException();
        public Adamantium.Graphics.Core.IRenderTarget CreateRenderTarget(uint width, uint height, Adamantium.Graphics.Core.MSAALevel msaa, Adamantium.Imaging.SurfaceFormat format, Adamantium.Graphics.Core.TextureLayout desiredLayout) => throw new System.NotSupportedException();
        public Adamantium.Graphics.Fonts.FontRenderer GetFontRenderer(Adamantium.Graphics.Core.IGraphicsDevice graphicsDevice) => throw new System.NotSupportedException();
    }
}
