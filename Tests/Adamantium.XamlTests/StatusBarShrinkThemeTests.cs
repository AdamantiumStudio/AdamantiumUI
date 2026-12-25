using System.Linq;
using System.Threading.Tasks;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A field of a status bar that shrinks cuts its text to itself, not over its neighbor.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class StatusBarShrinkThemeTests<TTheme> where TTheme : Theme, new()
{
    [Test]
    public async Task AShrunkField_HoldsItsTextInside()
    {
        HeadlessApplication.Start<TTheme>();
        var message = new StatusBarItem { Content = "Loading the charts of the outer belt, sheet by sheet" };
        StatusBar.SetShrinks(message, true);
        var bar = new StatusBar { Width = 220 };
        bar.Items.Add(message);
        bar.Items.Add(new StatusBarItem { Content = "Sheet 14 of 60" });
        await using var session = AutomationSession.InProcess(
            new Window { Width = 400, Height = 100, ClientWidth = 400, ClientHeight = 100, Content = bar });

        await session.WaitForIdleAsync();

        var text = message.GetVisualDescendants().OfType<TextBlock>().First();
        Assert.That(message.RenderSize.Width, Is.LessThan(200), "it did shrink");
        Assert.That(text.RenderSize.Width, Is.LessThanOrEqualTo(message.RenderSize.Width));
    }
}
