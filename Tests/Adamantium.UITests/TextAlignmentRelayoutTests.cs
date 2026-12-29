using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using NUnit.Framework;
using HorizontalTextAlignment = Adamantium.Graphics.Fonts.HorizontalTextAlignment;
using TextTrimming = Adamantium.Graphics.Fonts.TextTrimming;

namespace Adamantium.UITests;

// Right-aligned, trimmed text stands at the right edge of the slot it was GIVEN, whatever width it was measured against:
// the detail column of a list whose rows are reused stood short of the edge, by as much as the row's old label was wider.
public class TextAlignmentRelayoutTests
{
    private static void Settle(Window window)
    {
        for (var i = 0; i < 6; i++) Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
    }

    private static TextBlock Detail() => new()
    {
        Text = "Brush", FontSize = 14, HorizontalTextAlignment = HorizontalTextAlignment.Right,
        TextTrimming = TextTrimming.CharEllipses
    };

    private static double RightEdge(TextBlock block) =>
        block.Layout.GetTextData().Where(glyph => !char.IsWhiteSpace(glyph.Symbol)).Max(glyph => glyph.Rect.Right);

    [TestCase("Magenta", "Blue")]
    [TestCase("Blue", "Magenta")]
    public void RightAlignedText_StaysAtTheRightEdge_WhenItsColumnChanges(string before, string after)
    {
        var label = new TextBlock { Text = before, FontSize = 14 };
        var detail = Detail();
        Grid.SetColumn(detail, 1);
        var grid = new Grid { Width = 440 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(label);
        grid.Children.Add(detail);
        var window = new Window { Width = 600, Height = 200, Content = grid };
        Settle(window);

        label.Text = after;
        Settle(window);

        Assert.That(RightEdge(detail), Is.EqualTo(detail.RenderSize.Width).Within(1.0));
    }

    // A plain label neither wraps nor trims, so it is laid out with no width: its line stood at the left whatever it asked.
    [TestCase(HorizontalTextAlignment.Left, "Name", 0)]
    [TestCase(HorizontalTextAlignment.Center, "Name", 0.5)]
    [TestCase(HorizontalTextAlignment.Right, "Name", 1)]
    [TestCase(HorizontalTextAlignment.Center, "Name\nof two lines", 0.5)]
    public void APlainLabel_IsAlignedInItsSlot(HorizontalTextAlignment alignment, string text, double share)
    {
        var label = new TextBlock { Text = text, FontSize = 14, HorizontalTextAlignment = alignment };
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        panel.Children.Add(label);
        panel.Children.Add(new Border { Width = 150, Height = 50 });
        Settle(new Window { Width = 600, Height = 200, Content = panel });

        Assert.Multiple(() =>
        {
            Assert.That(label.RenderSize.Width, Is.EqualTo(150));
            for (var line = 0; line < label.Layout.LineCount; line++)
            {
                var top = label.Layout.GetLine(line).Top;
                var letters = label.Layout.GetTextData().Where(glyph => !char.IsWhiteSpace(glyph.Symbol)
                    && glyph.Rect.Top >= top - 1 && glyph.Rect.Top < top + label.Layout.GetLine(line).Height - 1).ToList();
                var left = letters.Min(glyph => glyph.Rect.Left);
                var right = 150 - letters.Max(glyph => glyph.Rect.Right);
                Assert.That(left, Is.EqualTo((left + right) * share).Within(2), $"line {line}");
            }
        });
    }

    [TestCase(HorizontalTextAlignment.Center)]
    [TestCase(HorizontalTextAlignment.Right)]
    public void ALabelWiderThanItsSlot_StartsAtItsLeft_AndLosesNoLetter(HorizontalTextAlignment alignment)
    {
        var label = LabelWiderThanItsSlot(alignment);
        var atTheLeft = LabelWiderThanItsSlot(HorizontalTextAlignment.Left);

        // The room a font leaves beside its letters is moved from one side to the other, and no more than that.
        var glyphs = label.Layout.GetTextData();
        Assert.Multiple(() =>
        {
            Assert.That(glyphs.Min(glyph => glyph.Rect.Left),
                Is.EqualTo(atTheLeft.Layout.GetTextData().Min(glyph => glyph.Rect.Left)).Within(1));
            Assert.That(new string(glyphs.Select(glyph => glyph.Symbol).ToArray()), Is.EqualTo(label.Text));
        });
    }

    private static TextBlock LabelWiderThanItsSlot(HorizontalTextAlignment alignment)
    {
        var label = new TextBlock
        {
            Text = "Much longer than the room there is", FontSize = 14, HorizontalTextAlignment = alignment
        };
        Settle(new Window { Width = 600, Height = 200, Content = new Grid { Width = 60, Children = { label } } });
        return label;
    }

    [Test]
    public void AlignmentChangedAlone_MovesAPlainLabel()
    {
        var label = new TextBlock { Text = "Name", FontSize = 14 };
        var window = new Window { Width = 600, Height = 200, Content = new Grid { Width = 300, Children = { label } } };
        Settle(window);

        label.HorizontalTextAlignment = HorizontalTextAlignment.Right;
        Settle(window);

        Assert.That(RightEdge(label), Is.EqualTo(300).Within(2));
    }

    [Test]
    public void APlainCenteredLabel_AsksForItsTextOnly_AndIsNotLaidOutAgainAtTheSameWidth()
    {
        var label = new TextBlock { Text = "Name", FontSize = 14, HorizontalTextAlignment = HorizontalTextAlignment.Center };
        var window = new Window { Width = 600, Height = 200, Content = new Grid { Width = 300, Children = { label } } };
        Settle(window);
        var before = label.Layout.Revision;

        label.InvalidateMeasure();
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(label.DesiredSize.Width, Is.LessThan(100));
            Assert.That(label.Layout.Revision, Is.EqualTo(before));
        });
    }

    // A measure whose size comes out the same has no arrange after it: the layout stayed at the measured width.
    [Test]
    public void AMeasureWithNoArrangeAfterIt_DoesNotMoveRightAlignedText()
    {
        var detail = Detail();
        var window = new Window { Width = 600, Height = 200, Content = new Grid { Width = 440, Children = { detail } } };
        Settle(window);

        detail.Measure(new Size<double>(200, double.PositiveInfinity), force: true);
        Settle(window);

        Assert.That(RightEdge(detail), Is.EqualTo(detail.RenderSize.Width).Within(1.0),
            "the text is aligned to the width it was measured against");
    }

    // Measured against a new width, the block was laid out again at its old slot before the arrange to the new one.
    [Test]
    public void ATrimmedBlock_IsLaidOutOncePerChangeOfWidth_AndNotAgainForTheSameOne()
    {
        var detail = Detail();
        detail.Text = "In olden times when wishing still helped one, there lived a king";
        var grid = new Grid { Width = 200, Children = { detail } };
        var window = new Window { Width = 600, Height = 200, Content = grid };
        Settle(window);

        var before = detail.Layout.Revision;
        for (var i = 0; i < 10; i++)
        {
            detail.InvalidateMeasure();
            Settle(window);
        }

        Assert.That(detail.Layout.Revision, Is.EqualTo(before), "measured again at the same width");
        for (var i = 1; i <= 10; i++)
        {
            grid.Width = 200 + i;
            Settle(window);
        }

        Assert.That(detail.Layout.Revision - before, Is.LessThanOrEqualTo(10));
    }
}
