using System.Linq;
using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The swatches of a palette stand side by side however wide its place is.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class ColorPaletteThemeTests<TTheme> where TTheme : Theme, new()
{
    [Test]
    public async Task Swatches_StandSideBySide_InAWidePlace()
    {
        HeadlessApplication.Start<TTheme>();
        var palette = new ColorPalette { Colors = [Colors.Red, Colors.Lime, Colors.Blue] };
        await using var session = AutomationSession.InProcess(
            new Window { Width = 600, Height = 300, ClientWidth = 600, ClientHeight = 300, Content = palette });
        await session.WaitForIdleAsync();

        var swatches = palette.GetVisualDescendants().OfType<ColorPaletteSwatch>().Take(2).ToArray();

        Assert.That(swatches[1].TranslatePoint(new Vector2<double>(0, 0), swatches[0]).X,
            Is.EqualTo(swatches[0].ActualWidth + 4).Within(1));
    }
}
