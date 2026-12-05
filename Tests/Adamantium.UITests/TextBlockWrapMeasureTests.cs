using System.Linq;
using Adamantium.Fonts;
using Adamantium.Graphics.Fonts;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Extensions;
using Adamantium.UITests.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A block that wraps to the width it is offered asks for its longest line, not all of it: centered, it stands
/// as wide as its words; its lines break where they did; stretched, it still takes its whole slot.</summary>
[TestFixture]
public class TextBlockWrapMeasureTests
{
    private static void Update(Window window)
    {
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(window);
        }
    }

    [TestCase(HorizontalTextAlignment.Left)]
    [TestCase(HorizontalTextAlignment.Center)]
    [TestCase(HorizontalTextAlignment.Right)]
    public void AShortWrappingBlock_AsksForItsLongestLine(HorizontalTextAlignment textAlignment)
    {
        var text = new TextBlock
        {
            Text = "Second & last\nline two", TextWrapping = TextWrapping.WrapByWords, FontSize = 20,
            HorizontalTextAlignment = textAlignment,
        };
        var plate = new Border { Child = text, HorizontalAlignment = HorizontalAlignment.Center };
        Update(new Window { Width = 800, Height = 300, Content = new Border { Width = 800, Child = plate } });

        Assert.Multiple(() =>
        {
            Assert.That(text.Layout.RenderingParameters.TextArea.Width, Is.EqualTo(text.ActualWidth).Within(1),
                "laid out again to the width it stands in");
            Assert.That(text.DesiredSize.Width, Is.GreaterThan(60).And.LessThan(300), "as wide as \"Second & last\"");
            Assert.That(plate.ActualWidth, Is.EqualTo(text.DesiredSize.Width).Within(1));
            Assert.That(text.Layout.LineCount, Is.EqualTo(2), "laid out again at its own width, its lines as they were");
            AssertDrawnInside(text);
        });
    }

    [Test]
    public void ARightToLeftBlock_IsDrawnInsideItsWidth()
    {
        var text = new TextBlock
        {
            Text = "שלום עולם\nשלום", TextWrapping = TextWrapping.WrapByWords, FontSize = 20,
            TextDirection = TextDirection.RightToLeft,
        };
        var plate = new Border { Child = text, HorizontalAlignment = HorizontalAlignment.Center };
        Update(new Window { Width = 800, Height = 300, Content = new Border { Width = 800, Child = plate } });

        Assert.Multiple(() =>
        {
            Assert.That(text.Layout.RenderingParameters.TextArea.Width, Is.EqualTo(text.ActualWidth).Within(1),
                "laid out again to the width it stands in");
            Assert.That(text.ActualWidth, Is.LessThan(300));
            Assert.That(text.Layout.LineCount, Is.EqualTo(2));
            AssertDrawnInside(text);
        });
    }

    [Test]
    public void ATrimmedBlockOfFewLines_KeepsItsEllipsisInside()
    {
        var text = new TextBlock
        {
            Text = string.Join(' ', Enumerable.Repeat("words that run on", 20)), TextWrapping = TextWrapping.WrapByWords,
            TextTrimming = TextTrimming.WordEllipses, MaxLines = 2, HorizontalTextAlignment = HorizontalTextAlignment.Right,
        };
        var plate = new Border { Child = text, HorizontalAlignment = HorizontalAlignment.Center, Width = 300 };
        Update(new Window { Width = 800, Height = 300, Content = plate });

        Assert.Multiple(() =>
        {
            Assert.That(text.Layout.LineCount, Is.EqualTo(2));
            Assert.That(text.Layout.GetTextData().Count(glyph => glyph.PositionInString < 0 && glyph.Symbol == '.'),
                Is.EqualTo(3), "trimmed with an ellipsis");
            AssertDrawnInside(text);
        });
    }

    // Upright text without slant: a glyph's ink is its rectangle, in the block's own coordinates.
    private static void AssertDrawnInside(TextBlock text)
    {
        foreach (var glyph in text.Layout.GetTextData().Where(glyph => !char.IsWhiteSpace(glyph.Symbol)))
        {
            Assert.That(glyph.Rect.Left, Is.GreaterThan(-0.01), $"'{glyph.Symbol}' drawn inside");
            Assert.That(glyph.Rect.Right, Is.LessThan(text.ActualWidth + 0.01), $"'{glyph.Symbol}' drawn inside");
        }
    }

    [Test]
    public void ALongWrappingBlock_StillWrapsToTheRoom()
    {
        var text = new TextBlock
        {
            Text = string.Join(' ', Enumerable.Repeat("words that run on", 20)), TextWrapping = TextWrapping.WrapByWords,
        };
        var plate = new Border { Child = text, HorizontalAlignment = HorizontalAlignment.Center, Width = 300 };
        Update(new Window { Width = 800, Height = 600, Content = plate });

        Assert.Multiple(() =>
        {
            Assert.That(text.Layout.LineCount, Is.GreaterThan(3));
            Assert.That(text.DesiredSize.Width, Is.LessThanOrEqualTo(300));
            Assert.That(text.DesiredSize.Width, Is.GreaterThan(250), "its longest line near the room");
        });
    }

    [Test]
    public void AStretchedWrappingBlock_TakesItsWholeSlot()
    {
        var text = new TextBlock { Text = "short", TextWrapping = TextWrapping.WrapByWords };
        var host = new Border { Child = text, Width = 400 };
        Update(new Window { Width = 800, Height = 300, Content = host });

        Assert.That(text.ActualWidth, Is.EqualTo(400).Within(1));
    }

    [Test]
    public void ABlockOfBlanks_AsksForNoWidth()
    {
        var text = new TextBlock { Text = "   ", TextWrapping = TextWrapping.WrapByWords };
        var plate = new Border { Child = text, HorizontalAlignment = HorizontalAlignment.Center };
        Update(new Window { Width = 800, Height = 300, Content = new Border { Width = 800, Child = plate } });

        Assert.That(text.DesiredSize.Width, Is.Zero);
    }

    [Test]
    public void AWrappingBlockWithAnExclusion_KeepsItsWholeRoom()
    {
        var text = new TextBlock
        {
            Text = "short", TextWrapping = TextWrapping.WrapByWords, Exclusions = [new Adamantium.Mathematics.Rectangle<float>(300, 0, 50, 50)],
        };
        var plate = new Border { Child = text, HorizontalAlignment = HorizontalAlignment.Center };
        Update(new Window { Width = 800, Height = 300, Content = new Border { Width = 800, Child = plate } });

        Assert.That(text.DesiredSize.Width, Is.EqualTo(800).Within(1));
    }

    [Test]
    public void AStretchedWrappingBlock_DrawsItsBackgroundAcrossItsWholeSlot()
    {
        var text = new TextBlock { Text = "short", TextWrapping = TextWrapping.WrapByWords, Background = Brushes.Red };
        var host = new Border { Child = text, Width = 400 };
        Update(new Window { Width = 800, Height = 300, Content = host });
        var recorder = new Recorder();

        text.Render(recorder);

        Assert.Multiple(() =>
        {
            Assert.That(text.DesiredSize.Width, Is.LessThan(100), "it asks for its word");
            Assert.That(recorder.Session.BlockTextSizes.Single().Width, Is.EqualTo(400).Within(1), "drawn where it stands");
        });
    }

    private sealed class Recorder : IDrawingContext
    {
        public RecordingDrawingSession Session { get; } = new();

        public IDrawingSession ForControl(IUIComponent component) => Session;
    }
}
