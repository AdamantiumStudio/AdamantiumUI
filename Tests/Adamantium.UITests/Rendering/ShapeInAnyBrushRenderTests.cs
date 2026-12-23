using System;
using System.Runtime.InteropServices;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using Adamantium.UI.Controls.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

/// <summary>A brush colors a figure and never changes it: in any red brush it is the figure drawn in red.</summary>
[TestFixture]
[Category("Gpu")]
public class ShapeInAnyBrushRenderTests
{
    private const int Dim = 96;
    private const int HalfPixelSeam = 26;

    private static readonly Rect Box = new(12, 14, 71, 63);
    private static readonly string[] RedBrushes = ["Linear", "Radial", "Pattern", "Noise", "Acrylic", "Picture"];
    private static readonly string[] ManyColored = ["Fractal", "Velvet", "Metal", "Wood"];
    private static readonly string[] Figures =
        ["Rect", "Rounded", "Ellipse", "Ring", "Sector", "Segment", "RingPart", "Triangle", "Hexagon", "Chevron"];

    private OffscreenTestRenderer _renderer;
    private BitmapSource _red;

    [OneTimeSetUp]
    public void CreateRenderer()
    {
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new DeviceResourceFactory(device));
        _renderer = new OffscreenTestRenderer(device, factory, Dim, Dim)
        {
            ClearColor = Colors.Black
        };

        var pixels = new byte[16 * 16 * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i + 2] = 255;
            pixels[i + 3] = 255;
        }

        _red = new BitmapSource(16, 16, 1, 1, SurfaceFormat.B8G8R8A8.UNorm, pixels);
    }

    [OneTimeTearDown]
    public void DisposeRenderer()
    {
        _renderer?.Dispose();
        _red?.Dispose();
    }

    private Brush Red(string kind) => kind switch
    {
        "Linear" => new LinearGradientBrush([new GradientStop(Colors.Red, 0), new GradientStop(Colors.Red, 1)]),
        "Radial" => new RadialGradientBrush([new GradientStop(Colors.Red, 0), new GradientStop(Colors.Red, 1)]),
        "Pattern" => new PatternBrush { Color1 = Colors.Red, Color2 = Colors.Red },
        "Noise" => new NoiseBrush { Color1 = Colors.Red, Color2 = Colors.Red },
        "Acrylic" => new MaterialBrush
        {
            Material = MaterialType.Acrylic, TintColor = Colors.Red, TintOpacity = 1, NoiseAmount = 0
        },
        "Picture" => new ImageBrush { Source = _red },
        "Fractal" => new FractalBrush { Color1 = Colors.Red, Color2 = Colors.Yellow },
        "Velvet" => new MaterialBrush { Material = MaterialType.Velvet },
        "Metal" => new MaterialBrush { Material = MaterialType.Metal },
        "Wood" => new MaterialBrush { Material = MaterialType.Wood },
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static TestControl Stage(Action<IDrawingSession> draw, Aura aura = null, double opacity = 1) => new()
    {
        Bounds = new Rect(0, 0, Dim, Dim), RenderSize = new Size<double>(Dim, Dim), RenderAction = draw, Aura = aura,
        Opacity = opacity,
    };

    private byte[] Draw(Action<IDrawingSession> draw) => Draw(new VisualRoot(Stage(draw), Dim, Dim));

    private byte[] Draw(VisualRoot root)
    {
        Assert.That(_renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();

        using var img = _renderer.RenderTarget.ResolveTexture.ToImage();
        var bytes = new byte[(int)img.TotalSizeInBytes];
        Marshal.Copy(img.DataPointer, bytes, 0, bytes.Length);
        return bytes;
    }

    private static Action<IDrawingSession> Card(Brush fill, Brush border, Thickness thickness) =>
        s => s.DrawBorder(fill, Box, new CornerRadius(18, 0, 9, 26), border, thickness);

    private static Action<IDrawingSession> Figure(string figure, Brush fill, Pen pen) => s => _ = figure switch
    {
        "Rect" => s.DrawRectangle(fill, Box, CornerRadius.Empty, pen),
        "Rounded" => s.DrawRectangle(fill, Box, new CornerRadius(18, 0, 9, 26), pen),
        "Ellipse" => s.DrawEllipse(Box, fill, 0, 360, EllipseType.Sector, pen),
        "Ring" => s.DrawEllipse(Box, fill, 0, 360, EllipseType.Sector, pen, 14),
        "Sector" => s.DrawEllipse(Box, fill, 30, 200, EllipseType.Sector, pen),
        "Segment" => s.DrawEllipse(Box, fill, 30, 200, EllipseType.EdgeToEdge, pen),
        "RingPart" => s.DrawEllipse(Box, fill, -40, 250, EllipseType.Sector, pen, 14),
        "Chevron" => s.DrawRegularPolygon(fill, Box, 3, pen, 9, 20),
        "Triangle" => s.DrawRegularPolygon(fill, Box, 3, pen, 0, 20),
        "Hexagon" => s.DrawRegularPolygon(fill, Box, 6, pen, 0, 20),
        _ => throw new ArgumentOutOfRangeException(nameof(figure)),
    };

    private static void AssertSame(byte[] drawn, byte[] plain, int most)
    {
        var worst = 0;
        var at = 0;
        for (var i = 0; i < plain.Length; i++)
        {
            if (i % 4 == 3 || Math.Abs(plain[i] - drawn[i]) <= worst) continue;
            worst = Math.Abs(plain[i] - drawn[i]);
            at = i / 4 * 4;
        }

        Assert.That(worst, Is.LessThanOrEqualTo(most), $"at ({at / 4 % Dim},{at / 4 / Dim}): " +
            $"{drawn[at + 2]},{drawn[at + 1]},{drawn[at]} for {plain[at + 2]},{plain[at + 1]},{plain[at]}");
        Assert.That(Array.Exists(plain[..^1], channel => channel == 255), "nothing drawn to compare");
    }

    private static void AssertSameBesideTheBrush(byte[] drawn, byte[] plain)
    {
        int elsewhere = 0, painted = 0, asked = 0;
        for (var i = 0; i < plain.Length; i += 4)
        {
            // Red in the plain figure is the brush's part; with no red at all there is nothing for it to touch.
            if (plain[i + 2] == 255)
            {
                asked++;
                painted += drawn[i] + drawn[i + 1] + drawn[i + 2] > 0 ? 1 : 0;
            }
            else if (plain[i + 2] == 0)
            {
                elsewhere += Math.Abs(plain[i] - drawn[i]) > 2 || drawn[i + 1] > 2 || drawn[i + 2] > 2 ? 1 : 0;
            }
        }

        Assert.That(elsewhere, Is.Zero, "pixels the brush reached outside its part of the figure");
        Assert.That(painted, Is.GreaterThan(asked / 2), "the brush drew in its part of the figure");
    }

    [Test]
    public void AFillInAnyBrushIsBordered([ValueSource(nameof(RedBrushes))] string kind)
    {
        var thickness = new Thickness(3, 9, 5, 2);
        AssertSame(Draw(Card(Red(kind), Brushes.Lime, thickness)), Draw(Card(Brushes.Red, Brushes.Lime, thickness)),
            kind == "Picture" ? HalfPixelSeam : 2);
    }

    // Two instances meet along a curve, where one draws both from one distance: a tenth of a color off at most there.
    [Test]
    public void ABorderHasItsShapeInAnyBrush([ValueSource(nameof(RedBrushes))] string kind,
        [Values(1, 4, 12)] double thickness, [Values] bool isFilled)
    {
        var sides = new Thickness(thickness, thickness + 3, thickness, thickness);
        var fill = isFilled ? Brushes.Blue : null;
        AssertSame(Draw(Card(fill, Red(kind), sides)), Draw(Card(fill, Brushes.Red, sides)),
            isFilled ? HalfPixelSeam : 2);
    }

    [Test]
    public void ABorderAndAFillInBrushesOfTheirOwn([ValueSource(nameof(RedBrushes))] string kind)
    {
        var blue = new LinearGradientBrush([new GradientStop(Colors.Blue, 0), new GradientStop(Colors.Blue, 1)]);
        var thickness = new Thickness(6);
        AssertSame(Draw(Card(blue, Red(kind), thickness)), Draw(Card(Brushes.Blue, Brushes.Red, thickness)),
            HalfPixelSeam);
    }

    [Test]
    public void ManyColorsStayInTheirPartOfACard([ValueSource(nameof(ManyColored))] string kind, [Values] bool isBorder)
    {
        var thickness = new Thickness(4, 9, 4, 6);
        AssertSameBesideTheBrush(
            Draw(isBorder ? Card(Brushes.Blue, Red(kind), thickness) : Card(Red(kind), Brushes.Blue, thickness)),
            Draw(isBorder ? Card(Brushes.Blue, Brushes.Red, thickness) : Card(Brushes.Red, Brushes.Blue, thickness)));
    }

    [Test]
    public void APenHasItsShapeInAnyBrush([ValueSource(nameof(Figures))] string figure,
        [Values("Linear", "Radial", "Pattern", "Noise", "Acrylic")] string kind, [Values(1, 7)] double thickness,
        [Values] bool isFilled)
    {
        var fill = isFilled ? Brushes.Blue : null;
        AssertSame(Draw(Figure(figure, fill, new Pen(Red(kind), thickness))),
            Draw(Figure(figure, fill, new Pen(Brushes.Red, thickness))), 2);
    }

    [Test]
    public void AFillHasItsShapeInAnyBrush([ValueSource(nameof(Figures))] string figure,
        [ValueSource(nameof(RedBrushes))] string kind)
    {
        AssertSame(Draw(Figure(figure, Red(kind), null)), Draw(Figure(figure, Brushes.Red, null)), 2);
    }

    [Test]
    public void ManyColorsStayInTheirPartOfAFigure([ValueSource(nameof(Figures))] string figure,
        [ValueSource(nameof(ManyColored))] string kind, [Values] bool isPen)
    {
        // The expander, which draws a cut ellipse's or a polygon's pen in a fractal, has one color for it.
        var plain = isPen ? Figure(figure, Brushes.Blue, new Pen(Brushes.Red, 6)) : Figure(figure, Brushes.Red, null);
        var drawn = isPen ? Figure(figure, Brushes.Blue, new Pen(Red(kind), 6)) : Figure(figure, Red(kind), null);
        AssertSameBesideTheBrush(Draw(drawn), Draw(plain));
    }

    [Test]
    public void AFillInAnyBrushIsOutlined([ValueSource(nameof(Figures))] string figure,
        [ValueSource(nameof(RedBrushes))] string kind)
    {
        var pen = new Pen(Brushes.Lime, 5);
        AssertSame(Draw(Figure(figure, Red(kind), pen)), Draw(Figure(figure, Brushes.Red, pen)), 2);
    }

    [Test]
    public void AnAuraIsOneRoundAFigureInAnyBrush([Values("Card", "Ellipse", "Hexagon")] string figure,
        [Values] bool isInner)
    {
        byte[] Drawn(Brush outline)
        {
            var draw = figure == "Card"
                ? Card(Brushes.Blue, outline, new Thickness(5))
                : Figure(figure, Brushes.Blue, new Pen(outline, 5));
            var aura = new Aura { Radius = 10, Color = Colors.Lime, Opacity = 0.8, Inner = isInner };
            return Draw(new VisualRoot(Stage(draw, aura), Dim, Dim));
        }

        AssertSame(Drawn(Red("Linear")), Drawn(Brushes.Red), HalfPixelSeam);
    }

    [Test]
    public void AFadedCardFadesOnceInAnyBrush()
    {
        byte[] Drawn(Brush border) =>
            Draw(new VisualRoot(Stage(Card(null, border, new Thickness(6)), opacity: 0.5), Dim, Dim));

        var plain = Drawn(Brushes.Red);
        var drawn = Drawn(Red("Linear"));
        var left = (Dim / 2 * Dim + (int)Box.X + 3) * 4 + 2;
        Assert.That(drawn[left], Is.EqualTo(plain[left]).Within(2));
        Assert.That(plain[left], Is.InRange(100, 150));
    }

    [Test]
    public void ASeeThroughBorderShowsNoFillInAnyBrush()
    {
        var half = new Color(255, 0, 0, 128);
        var gradient = new LinearGradientBrush([new GradientStop(half, 0), new GradientStop(half, 1)]);
        var pixels = Draw(Card(Brushes.Blue, gradient, new Thickness(8)));

        var left = (Dim / 2 * Dim + (int)Box.X + 3) * 4;
        Assert.That(pixels[left], Is.Zero, "blue under the border");
        Assert.That(pixels[left + 2], Is.EqualTo(128).Within(3));
    }

    [Test]
    public void AFigureGivenAnotherPenIsTheOneDrawnNew([ValueSource(nameof(Figures))] string figure,
        [Values("Linear", "Pattern", "Fractal", "Acrylic")] string kind)
    {
        var stage = Stage(Figure(figure, Brushes.Blue, new Pen(Red(kind), 2)));
        var root = new VisualRoot(stage, Dim, Dim);
        Draw(root);
        foreach (var pen in new[] { new Pen(Brushes.Lime, 4), new Pen(Red(kind), 9) })
        {
            stage.RenderAction = Figure(figure, Brushes.Blue, pen);
            stage.Invalidate();
            var changed = Draw(root);
            AssertSame(changed, Draw(Figure(figure, Brushes.Blue, pen)), 0);
        }
    }

    [Test]
    public void ARingScalesWithItsElement([Values("Plain", "Linear", "Picture", "Fractal")] string kind,
        [Values(0, 30)] double angle)
    {
        var fill = kind == "Plain" ? Brushes.Red : Red(kind);
        var stage = Stage(s => s.DrawEllipse(new Rect(8, 8, 80, 80), fill, 0, 360, EllipseType.Sector, null, 20));
        stage.RenderTransform = new Transform { ScaleX = 0.5, ScaleY = 0.5, RotationAngle = angle, TranslateX = 30 };
        var pixels = Draw(new VisualRoot(stage, Dim, Dim));

        var covered = 0.0;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            covered += pixels[i + 3] == 0 ? 0 : pixels[i + 2] > 0 ? 1 : 0;
        }

        // Half a size: a ring from 10 to 20 from its middle, against a disc of 1257 with the thickness left as it was.
        Assert.That(covered, Is.InRange(850, 1060));
    }

    [TestCase("Rect")]
    [TestCase("Ellipse")]
    public void ADashedPenHasItsDashesInAGradient(string figure)
    {
        foreach (var isFitted in new[] { false, true })
        {
            Pen Dashed(Brush brush) => new(brush, 2, 0, [9, 5], fitDashesToContour: isFitted);

            AssertSame(Draw(Figure(figure, Brushes.Blue, Dashed(Red("Linear")))),
                Draw(Figure(figure, Brushes.Blue, Dashed(Brushes.Red))), 2);
        }
    }

    [Test]
    public void AHairlineIsOneInAnyBrush([ValueSource(nameof(Figures))] string figure,
        [Values("Linear", "Pattern", "Acrylic")] string kind)
    {
        Pen Hairline(Brush brush) => new(brush, 0.02) { MinimumDeviceThickness = 1 };

        AssertSame(Draw(Figure(figure, null, Hairline(Red(kind)))),
            Draw(Figure(figure, null, Hairline(Brushes.Red))), 2);
    }

    [Test]
    public void APictureOnAPenOfNoWidthPaintsNothing([Values("Rect", "Ellipse", "Hexagon")] string figure) =>
        AssertSame(Draw(Figure(figure, Brushes.Blue, new Pen(Red("Picture"), 0))),
            Draw(Figure(figure, Brushes.Blue, null)), 40);

    [Test]
    public void AFillPaintedLaterAppearsUnderAPenInAGradient()
    {
        var fill = new SolidColorBrush(new Color(0, 0, 255, 0));
        var ellipse = new Ellipse
        {
            Width = Dim, Height = Dim, Fill = fill, Stroke = Red("Linear"), StrokeThickness = 6
        };
        var root = new VisualRoot(ellipse, Dim, Dim);
        ((IMeasurableComponent)root).Measure(new Size<double>(Dim, Dim));
        ((IMeasurableComponent)root).Arrange(new Rect(new Size<double>(Dim, Dim)));
        var middle = (Dim / 2 * Dim + Dim / 2) * 4;
        Assert.That(Draw(root)[middle], Is.Zero);

        fill.Color = Colors.Blue;
        Assert.That(Draw(root)[middle], Is.EqualTo(255), "the fill, transparent when it was recorded");
    }

    [Test]
    public void ATurnedFigureOfARasterIsOutlined([Values("Rounded", "Ellipse", "Hexagon")] string figure,
        [Values("Plain", "Linear", "Pattern", "Fractal")] string kind)
    {
        int Outlined(DrawingMode mode)
        {
            var turned = Stage(Figure(figure, Brushes.Blue, new Pen(kind == "Plain" ? Brushes.Red : Red(kind), 8)));
            turned.RenderTransform = new Transform { RotationAngle = 30, ScaleX = 0.6, ScaleY = 0.6, TranslateX = 36 };
            var host = Stage(null);
            host.DrawingMode = mode;
            host.Add(turned);
            var pixels = Draw(new VisualRoot(host, Dim, Dim));
            var outlined = 0;
            for (var i = 0; i < pixels.Length; i += 4)
            {
                outlined += pixels[i + 2] > 100 ? 1 : 0;
            }

            return outlined;
        }

        var wanted = Outlined(DrawingMode.Vector);
        Assert.That(wanted, Is.GreaterThan(200));
        Assert.That(Outlined(DrawingMode.Raster), Is.InRange(wanted * 0.8, wanted * 1.25));
    }
}
