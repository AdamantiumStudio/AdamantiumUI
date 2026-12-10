using System.Linq;
using Adamantium.Graphics.Fonts;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A trimmed label a little too long for its slot ends in an ellipsis inside it, even when what does not fit
/// is its last word; a label given the width it asks for is shown whole.</summary>
[TestFixture]
public class TrimmedLabelFitTests
{
    private static TextBlock Shown(string caption, Border slot)
    {
        var text = new TextBlock { Text = caption, FontSize = 14, TextTrimming = TextTrimming.CharEllipses };
        slot.Child = text;
        var window = new Window { Width = 400, Height = 100, Content = slot };
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(window);
        }

        return text;
    }

    private static string Drawn(TextBlock text) =>
        new(text.Layout.GetTextData().Where(glyph => glyph.Symbol != '\n').Select(glyph => glyph.Symbol).ToArray());

    // What does not fit is the last word, after a blank: "м" alone, or "м" after "60" that fits.
    [TestCase("Плавный · 60 м")]
    [TestCase("Плавный · 2 м")]
    [TestCase("Плавный · 300 м")]
    public void ALabelJustTooLong_EndsInAnEllipsisInsideItsSlot(string caption)
    {
        var text = Shown(caption, new Border { Width = 86 });

        Assert.Multiple(() =>
        {
            Assert.That(Drawn(text), Does.EndWith("..."), "trimmed");
            foreach (var glyph in text.Layout.GetTextData().Where(glyph => !char.IsWhiteSpace(glyph.Symbol)))
            {
                Assert.That(glyph.Rect.Right, Is.LessThan(text.ActualWidth + 0.01), $"'{glyph.Symbol}' drawn inside");
            }
        });
    }

    // A label that does not trim keeps its last letter, past its edge or not.
    [Test]
    public void ALetterWiderThanItsLabel_IsStillDrawn_WhereNothingTrims()
    {
        var text = new TextBlock { Text = "W", FontSize = 20, Width = 10, TextTrimming = TextTrimming.None };
        var window = new Window { Width = 400, Height = 100, Content = text };
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(window);
        }

        Assert.That(Drawn(text), Is.EqualTo("W"));
    }

    [TestCase("Плавный · 60 м")]
    [TestCase("Ridged · 1500 m")]
    [TestCase("j")]
    public void ALabelGivenTheWidthItAsksFor_IsShownWhole(string caption)
    {
        var text = Shown(caption, new Border { HorizontalAlignment = HorizontalAlignment.Left });

        Assert.That(Drawn(text), Is.EqualTo(caption));
    }
}
