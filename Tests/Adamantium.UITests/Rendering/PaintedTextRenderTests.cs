using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics.Vector;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

// Letters in a brush of more than one color are drawn by their outlines. A brush whose colors are all one is drawn
// where that color is, so the two pictures say whether the outlines stand where the glyphs do.
[TestFixture]
[Category("Gpu")]
public class PaintedTextRenderTests
{
    private const int Width = 240;
    private const int Height = 120;

    private OffscreenTestRenderer _renderer;
    private VisualRoot _root;
    private TextBlock _block;

    [SetUp]
    public void SetUp()
    {
        var device = GpuTestDevice.Device;
        _renderer = new OffscreenTestRenderer(device, new RenderUnitFactory(device, new GlyphsOnlyResourceFactory()),
            Width, Height) { ClearColor = Colors.Black };
        _block = new TextBlock { Text = "Hamburg", Foreground = Brushes.White, FontSize = 40 };
        var canvas = new Canvas();
        Canvas.SetLeft(_block, 20);
        Canvas.SetTop(_block, 20);
        canvas.Children.Add(_block);
        _root = new VisualRoot(canvas, Width, Height);
    }

    [TearDown]
    public void TearDown() => _renderer.Dispose();

    private byte[] Draw()
    {
        // The glyphs land in the atlas over the first frames.
        for (var i = 0; i < 4; i++)
        {
            ((IMeasurableComponent)_root).Measure(new Size<double>(Width, Height));
            ((IMeasurableComponent)_root).Arrange(new Rect(0, 0, Width, Height));
            Assert.That(_renderer.RenderFrame(_root), Is.True, "off-screen frame must render");
            TreeLoop.MarksOf(_root).Clear();
        }

        return Pixels();
    }

    private byte[] Pixels()
    {
        using var image = _renderer.RenderTarget.ResolveTexture.ToImage();
        var pixels = new byte[(int)image.TotalSizeInBytes];
        Marshal.Copy(image.DataPointer, pixels, 0, pixels.Length);
        return pixels;
    }

    private static LinearGradientBrush Gradient(Color from, Color to) => new(
    [
        new GradientStop(from, 0),
        new GradientStop(to, 1),
    ])
    {
        StartPoint = new Vector2<double>(0, 0), EndPoint = new Vector2<double>(1, 0),
    };

    private static LinearGradientBrush Flat() => Gradient(Colors.White, Colors.White);

    private static void ExpectSame(byte[] expected, byte[] actual, double share)
    {
        double paper = expected[1], light = 0, elsewhere = 0, difference = 0;
        for (var i = 1; i < expected.Length; i += 4)
        {
            light += Math.Abs(expected[i] - paper);
            elsewhere += Math.Abs(expected[i] - actual[i]);
            difference += Math.Abs(actual[i] - paper) - Math.Abs(expected[i] - paper);
        }

        TestContext.Out.WriteLine($"{elsewhere / light:P1} stands elsewhere, {difference / light:P1} heavier");
        Assert.That(light, Is.GreaterThan(100_000), "the text is drawn");
        Assert.That(elsewhere / light, Is.LessThan(share));
    }

    private static (long First, long Third) Channels(byte[] pixels, int fromColumn, int toColumn)
    {
        long first = 0, third = 0;
        for (var y = 0; y < Height; y++)
        for (var x = fromColumn; x < toColumn; x++)
        {
            var i = (y * Width + x) * 4;
            first += pixels[i];
            third += pixels[i + 2];
        }

        return (first, third);
    }

    private static int LastLitColumn(byte[] pixels) => Enumerable.Range(0, pixels.Length / 4)
        .Where(i => pixels[i * 4] > 64 || pixels[i * 4 + 1] > 64 || pixels[i * 4 + 2] > 64).Max(i => i % Width);

    private static bool IsRed(byte[] pixels, int i) => Math.Max(pixels[i], pixels[i + 2]) > 200 &&
                                                       Math.Min(pixels[i], pixels[i + 2]) < 40 && pixels[i + 1] < 40;

    [Test]
    public void ABrushOfOneColor_LooksAsThatColor()
    {
        var plain = Draw();
        _block.Foreground = Flat();

        ExpectSame(plain, Draw(), 0.07);
    }

    [Test]
    public void SmallText_LooksAsInOneColor()
    {
        _block.Text = "The quick brown fox jumps over";
        _block.FontSize = 13;
        var plain = Draw();
        _block.Foreground = Flat();

        ExpectSame(plain, Draw(), 0.17);
    }

    [TestCase("Hamburg", 40, 0.07)]
    [TestCase("The quick brown fox jumps over", 13, 0.17)]
    public void DarkText_LooksAsInOneColor(string text, double size, double share)
    {
        _renderer.ClearColor = Colors.White;
        _block.Text = text;
        _block.FontSize = size;
        _block.Foreground = Brushes.Black;
        var plain = Draw();
        _block.Foreground = Gradient(Colors.Black, Colors.Black);

        ExpectSame(plain, Draw(), share);
    }

    [Test]
    public void LettersOfABrush_HaveNoHolesAtAnySize()
    {
        var holes = new List<string>();
        for (var size = 40.0; size < 56; size += 0.7)
        {
            _block.FontSize = size;
            _block.Foreground = Brushes.White;
            var plain = Draw();
            _block.Foreground = Flat();
            var painted = Draw();
            for (var i = 1; i < plain.Length; i += 4)
            {
                if (plain[i] > 128 && painted[i] == 0)
                {
                    holes.Add($"{size:F1}: {i / 4 % Width}, {i / 4 / Width}");
                }
            }
        }

        Assert.That(holes, Is.Empty);
    }

    [Test]
    public void AGradient_RunsAcrossTheWholeText()
    {
        _block.Foreground = Gradient(Colors.Red, Colors.Blue);
        var pixels = Draw();
        var right = LastLitColumn(pixels);
        var start = Channels(pixels, 0, 40);
        var end = Channels(pixels, right - 12, Width);

        // Red is the first channel or the third, whichever the picture has it in; blue is the other.
        Assert.That(Math.Sign(start.First - start.Third), Is.EqualTo(-Math.Sign(end.First - end.Third)));
        Assert.That(Math.Max(start.First, start.Third), Is.GreaterThan(5 * Math.Min(start.First, start.Third)));
        Assert.That(Math.Max(end.First, end.Third), Is.GreaterThan(5 * Math.Min(end.First, end.Third)));
    }

    private static IEnumerable<TestCaseData> Fills()
    {
        yield return Fill("ARadialGradient_FillsTheLetters",
            () => new RadialGradientBrush([new GradientStop(Colors.Yellow, 0), new GradientStop(Colors.Red, 1)]));
        yield return Fill("APattern_FillsTheLetters",
            () => new PatternBrush { Color1 = Colors.Yellow, Color2 = Colors.Lime, CellSize = 6 });
        yield return Fill("Noise_FillsTheLetters",
            () => new NoiseBrush { Color1 = Colors.Yellow, Color2 = Colors.White, Scale = 20 });
        yield return Fill("AFractal_IsSeenThroughTheLetters", () => new FractalBrush());

        static TestCaseData Fill(string name, Func<Brush> brush) => new TestCaseData(brush).SetName(name);
    }

    [TestCaseSource(nameof(Fills))]
    public void ABrush_FillsTheLettersAndNothingElse(Func<Brush> brush)
    {
        var plain = Draw();
        _block.Foreground = brush();
        var painted = Draw();

        int inside = 0, outside = 0;
        for (var i = 0; i < plain.Length; i += 4)
        {
            var isLit = painted[i] > 12 || painted[i + 1] > 12 || painted[i + 2] > 12;
            inside += isLit && plain[i + 1] > 12 ? 1 : 0;
            outside += isLit && plain[i + 1] <= 12 ? 1 : 0;
        }

        Assert.That(inside, Is.GreaterThan(400));
        Assert.That(outside, Is.LessThan(inside / 10));
    }

    [Test]
    public void ARunsBrush_FillsItAlone_ItsUnderlineWithIt()
    {
        _block.Text = null;
        _block.Inlines.Add(new Run { Text = "Ham" });
        _block.Inlines.Add(new Run
        {
            Text = "burg", Foreground = Gradient(Colors.Red, Colors.Red), TextDecorations = TextDecorations.Underline,
        });
        var pixels = Draw();
        var white = Enumerable.Range(0, Width * Height)
            .Count(at => pixels[at * 4] > 200 && pixels[at * 4 + 1] > 200 && pixels[at * 4 + 2] > 200);
        var redInRow = Enumerable.Range(0, Height)
            .Select(y => Enumerable.Range(0, Width).Count(x => IsRed(pixels, (y * Width + x) * 4))).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(white, Is.GreaterThan(100), "the first run keeps the block's color");
            Assert.That(redInRow.Sum(), Is.GreaterThan(200), "the second takes its brush");
            Assert.That(redInRow.Max(), Is.GreaterThan(70), "and so does the line under it, longer than any stroke");
        });
    }

    [Test]
    public void TextEffects_MoveTheLettersOfABrush_AsThoseOfAColor()
    {
        _block.TextEffects.Add(new TextEffect
        {
            PositionStart = 1, PositionCount = 3, Transform = new Transform { RotationAngle = -20, TranslateY = 10 },
        });
        _block.TextEffects.Add(new TextEffect
        {
            PositionStart = 5, PositionCount = 2, TransformOrigin = TextEffectOrigin.Element,
            Transform = new Transform { TranslateX = 6, TranslateY = -8 },
        });
        var plain = Draw();
        _block.Foreground = Flat();

        ExpectSame(plain, Draw(), 0.15);
    }

    [Test]
    public void AnEffectsClip_CutsTheLettersOfABrush_AsThoseOfAColor()
    {
        _block.TextEffects.Add(new TextEffect
        {
            PositionStart = 0, PositionCount = 7, TransformOrigin = TextEffectOrigin.Element,
            Transform = new Transform { TranslateX = 10 }, Clip = new RectangleGeometry(new Rect(0, 0, 100, 30)),
        });
        var plain = Draw();
        _block.Foreground = Flat();

        ExpectSame(plain, Draw(), 0.15);
    }

    [Test]
    public void AnEffectChanged_MovesTheLettersOfABrush()
    {
        var effect = new TextEffect
        {
            PositionStart = 0, PositionCount = 7, TransformOrigin = TextEffectOrigin.Element,
            Transform = new Transform(),
        };
        _block.TextEffects.Add(effect);
        _block.Foreground = Flat();
        var before = LastLitColumn(Draw());
        effect.Transform.TranslateX = 15;

        Assert.That(LastLitColumn(Draw()) - before, Is.EqualTo(15).Within(1));
    }

    [Test]
    public void AGlowAndAReflection_StandUnderTheLettersOfABrush_AsUnderThoseOfAColor()
    {
        _block.TextGlow = new TextGlow { Color = Colors.Gray, Radius = 4 };
        _block.TextReflection = new TextReflection { Opacity = 0.8, Size = 0.8 };
        var plain = Draw();
        _block.Foreground = Flat();

        ExpectSame(plain, Draw(), 0.09);
    }

    // An effect's brush of one color looks as that color does, and leaves the letters outside its range as they were.
    [TestCase(false)]
    [TestCase(true)]
    public void AnEffectsBrush_FillsItsRange_AsAColorDoes(bool overABrush)
    {
        if (overABrush)
        {
            _block.Foreground = Gradient(Colors.Gray, Colors.Gray);
        }

        var effect = new TextEffect
        {
            PositionStart = 2, PositionCount = 3, Foreground = Brushes.White,
            Transform = new Transform { TranslateY = 6 },
        };
        _block.TextEffects.Add(effect);
        var plain = Draw();
        effect.Foreground = Flat();

        ExpectSame(plain, Draw(), 0.09);
    }

    [Test]
    public void AnEffectsGradient_SpansTheLettersOfItsRange()
    {
        _block.Foreground = Brushes.Lime;
        _block.TextEffects.Add(new TextEffect
        {
            PositionStart = 0, PositionCount = 4, Foreground = Gradient(Colors.Red, Colors.Blue),
        });
        var pixels = Draw();
        var last = LastLitColumn(pixels);
        var start = Channels(pixels, 20, 40);
        var end = Channels(pixels, 90, 115);
        var beyond = Channels(pixels, last - 20, last);

        Assert.Multiple(() =>
        {
            Assert.That(Math.Sign(start.First - start.Third), Is.EqualTo(-Math.Sign(end.First - end.Third)),
                "one end of the range is red, the other blue");
            Assert.That(beyond, Is.EqualTo((0L, 0L)), "past the range the text's own color, green");
        });
    }

    [Test]
    public void AColorGlyphsPartsInTheTextsColor_AreDrawnUnderABrush()
    {
        var path = System.IO.Path.Combine(TestContext.CurrentContext.TestDirectory, "Fonts", "test_glyphs-glyf_colr_1.ttf");
        var font = Adamantium.Fonts.Typeface.LoadFont(path, 3).GetFont(0);
        var inTheTextsColor = Enumerable.Range(0xF0000, 0x1000).First(codepoint =>
            font.TryGetGlyphIndex(codepoint, out var glyph) && font.GetColorPaint(glyph).Any(operation =>
                operation.Fill?.Stops is { Count: 1 } stops && stops[0].Color == null));
        _block.FontFamily = new FontFamily(new Uri(path));
        _block.Text = char.ConvertFromUtf32(inTheTextsColor);
        var plain = Draw();
        _block.Foreground = Flat();

        ExpectSame(plain, Draw(), 0.02);
    }

    // What a print lays under the glyphs as a picture.
    [Test]
    public void ASnapshotOfTheEffects_HasTheReflectionOfTheLettersOfABrush_WithoutTheLetters()
    {
        _block.TextReflection = new TextReflection { Opacity = 1, Size = 1 };
        var plain = SnapshotOfEffects();
        _block.Foreground = Flat();

        ExpectSame(plain, SnapshotOfEffects(), 0.15);

        byte[] SnapshotOfEffects()
        {
            Draw();
            _renderer.Cache.SetContent(Adamantium.UI.Core.Rendering.SnapshotContent.GlyphEffects);
            _renderer.Cache.Dirty.MarkStructural();
            Assert.That(_renderer.RenderFrame(_root), Is.True);
            var pixels = Pixels();
            _renderer.Cache.SetContent(Adamantium.UI.Core.Rendering.SnapshotContent.Subtree);
            return pixels;
        }
    }

    [Test]
    public void AStopRecolored_RepaintsTheLetters()
    {
        var brush = Gradient(Colors.Red, Colors.Red);
        _block.Foreground = brush;
        var red = Channels(Draw(), 0, Width);
        brush.GradientStops[0].Color = Colors.Blue;
        brush.GradientStops[1].Color = Colors.Blue;
        var blue = Channels(Draw(), 0, Width);

        Assert.That(Math.Sign(red.First - red.Third), Is.EqualTo(-Math.Sign(blue.First - blue.Third)));
        Assert.That(Math.Max(blue.First, blue.Third), Is.GreaterThan(5 * Math.Min(blue.First, blue.Third)));
    }

    [Test]
    public void ARunsStopRecolored_RepaintsIt_WithoutLayingTheTextOut()
    {
        var brush = Gradient(Colors.Red, Colors.Red);
        _block.Text = null;
        _block.Inlines.Add(new Run { Text = "Hamburg", Foreground = brush });
        var red = Channels(Draw(), 0, Width);
        var revision = _block.Layout.Revision;
        brush.GradientStops[0].Color = Colors.Blue;
        brush.GradientStops[1].Color = Colors.Blue;
        var blue = Channels(Draw(), 0, Width);

        Assert.That(Math.Sign(red.First - red.Third), Is.EqualTo(-Math.Sign(blue.First - blue.Third)));
        Assert.That(_block.Layout.Revision, Is.EqualTo(revision));
    }

    [Test]
    public void AReflectionOfABrush_LiesUnderTheLineBelow()
    {
        _block.Text = null;
        _block.FontSize = 30;
        _block.Inlines.Add(new Run
        {
            Text = "HHHHHHH", Foreground = Gradient(Colors.Red, Colors.Red),
            TextReflection = new TextReflection { Opacity = 1, Size = 1 },
        });
        _block.Inlines.Add(new LineBreak());
        _block.Inlines.Add(new Run { Text = "HHHHHHH" });
        var pixels = Draw();
        _block.Inlines[0] = new Run { Text = "HHHHHHH" };
        var plain = Draw();

        var covered = Enumerable.Range(Width * 60, Width * (Height - 60))
            .Count(at => plain[at * 4 + 1] > 250 && pixels[at * 4 + 1] < 200);
        Assert.That(covered, Is.Zero, "no white pixel of the second line is under the first one's reflection");
    }

    [Test]
    public void ALineUnderLettersOfABrush_TakesTheColorsTheLettersHaveAboveIt()
    {
        _block.Text = null;
        _block.Inlines.Add(new Run
        {
            Text = "Hamburg", Foreground = new LinearGradientBrush(
            [
                new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1),
            ])
            {
                StartPoint = new Vector2<double>(0, 0), EndPoint = new Vector2<double>(0, 1),
            },
            TextDecorations = TextDecorations.Underline,
        });
        var pixels = Draw();
        var longest = Enumerable.Range(0, Height).MaxBy(y => Enumerable.Range(0, Width)
            .Count(x => pixels[(y * Width + x) * 4] + pixels[(y * Width + x) * 4 + 2] > 200));
        var middle = (longest * Width + 60) * 4;
        var top = Channels(pixels, 0, Width);

        Assert.That(top.First, Is.GreaterThan(0));
        Assert.That(Math.Max(pixels[middle], pixels[middle + 2]), Is.GreaterThan(180));
        Assert.That(Math.Min(pixels[middle], pixels[middle + 2]), Is.LessThan(70), "blue, as the letters end");
    }

    [Test]
    public void ALineOfTheSameLetters_IsTheSameShape_WhereverItStands()
    {
        Draw();
        var glyphs = TextGlyph.Of(null, _block.Layout, said: false);
        var moved = TextGlyph.Of(new TextRenderingParameters { TextArea = new Rectangle<int>(7, 30, 100, 100) },
            _block.Layout, said: false);

        Assert.That(new LineShape(moved), Is.EqualTo(new LineShape(glyphs)));
        Assert.That(new LineShape(glyphs[1..]), Is.Not.EqualTo(new LineShape(glyphs)));
    }

    [Test]
    public void TextOnACanvas_TakesABrush()
    {
        var canvas = new InfiniteCanvas();
        var item = new TextItem(new Vector2<double>(10, 10), "Hamburg", Gradient(Colors.Red, Colors.Red), 40);
        var content = new TestControl { RenderAction = session => item.Render(session, canvas) };
        content.Bounds = new Rect(0, 0, Width, Height);
        content.RenderSize = new Size<double>(Width, Height);
        _root = new VisualRoot(content, Width, Height);
        var pixels = Draw();

        Assert.That(Enumerable.Range(0, Width * Height).Count(at => IsRed(pixels, at * 4)), Is.GreaterThan(400));
    }

    private static IEnumerable<TestCaseData> Flowing()
    {
        foreach (var where in new[] { "Block", "Run", "Reflected" })
        {
            yield return new TestCaseData(where, new NoiseBrush { Animate = true, Color1 = Colors.Red, Scale = 20 })
                .SetName($"AFlowingNoise_FlowsInTheLetters_{where}");
            yield return new TestCaseData(where, new FractalBrush { Animate = true, Fractal = FractalType.Julia })
                .SetName($"AMorphingFractal_MorphsInTheLetters_{where}");
        }
    }

    [TestCaseSource(nameof(Flowing))]
    public void ABrushThatFlows_FlowsInTheLetters(string where, Brush brush)
    {
        TreeLoop.GiveContext(_root, TreeLoop.Context);
        if (where == "Run")
        {
            _block.Text = null;
            _block.Inlines.Add(new Run { Text = "Hamburg", Foreground = brush });
        }
        else
        {
            _block.Foreground = brush;
            _block.TextReflection = where == "Reflected" ? new TextReflection { Opacity = 1, Size = 1 } : null;
        }

        var before = Draw();
        Assert.That(_renderer.Cache.Moves, Is.True, "the frame asks for the next");
        TreeLoop.Animations.Tick(3);
        _renderer.RenderFrame(_root);
        var after = Pixels();
        TreeLoop.Animations.Reset();

        var changed = Enumerable.Range(0, before.Length).Count(i => Math.Abs(before[i] - after[i]) > 8);
        TestContext.Out.WriteLine($"{changed} changed");
        Assert.That(changed, Is.GreaterThan(200), "with no recording between");
    }

    [Test]
    public void OneColorAgain_GoesBackToTheGlyphs()
    {
        var plain = Draw();
        _block.Foreground = Gradient(Colors.Red, Colors.Blue);
        Draw();
        _block.Foreground = Brushes.White;

        ExpectSame(plain, Draw(), 0.001);
    }
}
