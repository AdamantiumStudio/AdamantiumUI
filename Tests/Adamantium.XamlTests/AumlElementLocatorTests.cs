using System;
using System.Linq;
using Adamantium.UI.Core.Markup;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The element a caret in the markup is in, which the designer outlines. '|' marks the caret.</summary>
[TestFixture]
public class AumlElementLocatorTests
{
    private static string FindNames(string marked)
    {
        var lines = marked.Split('\n');
        var line = Array.FindIndex(lines, text => text.Contains('|'));
        var column = lines[line].IndexOf('|');
        var markup = marked.Replace("|", string.Empty);
        var clean = markup.Split('\n');

        var names = AumlElementLocator.FindEnclosing(markup, line + 1, column + 1)
            .Select(at => new string(clean[at.Line - 1][(at.Position - 1)..].TakeWhile(char.IsLetterOrDigit).ToArray()));
        return string.Join(" ", names);
    }

    [TestCase("<Grid>\n  <Text|Block/>\n</Grid>", "TextBlock Grid", TestName = "InATag")]
    [TestCase("<Grid>\n  |<TextBlock/>\n</Grid>", "TextBlock Grid", TestName = "RightBeforeATag")]
    [TestCase("<Grid>\n  <TextBlock/>|\n</Grid>", "TextBlock Grid", TestName = "RightAfterATag")]
    [TestCase("<Grid>\n| <TextBlock/>\n</Grid>", "Grid", TestName = "BetweenTags")]
    [TestCase("<Grid>\n  <TextBlock/>\n</Gr|id>", "Grid", TestName = "InAClosingTag")]
    [TestCase("<Grid><A><B/></A><C>wo|rd</C></Grid>", "C Grid", TestName = "InAnElementsText")]
    [TestCase("|<!-- a word -->\n<Grid/>", "", TestName = "BeforeTheRoot")]
    [TestCase("<Grid>\n  <TextBlock Te|xt=\"a\"/>\n  <Broken", "TextBlock Grid", TestName = "BeforeABreak")]
    public void ACaret_IsInTheElementsAroundIt(string marked, string names)
    {
        Assert.That(FindNames(marked), Is.EqualTo(names));
    }
}
