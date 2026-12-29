using System.Threading.Tasks;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>An open panel is a layer of its own over the page: Tab stays in the layer it is in, Ctrl+Tab goes from one
/// to the other, and a closed panel is not gone into.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class SlidePanelKeyboardTests<TTheme> where TTheme : Theme, new()
{
    [Test]
    public async Task CtrlTab_GoesIntoThePanel_AndBack_WhileTabStaysInItsLayer()
    {
        HeadlessApplication.Start<TTheme>();
        var first = new Button { Content = "Settings" };
        var second = new Button { Content = "Doors" };
        var inside = new Button { Content = "Night light" };
        var panel = new SlidePanel
        {
            Placement = Dock.Right, Width = 200, SlideDuration = 0, ShowCloseButton = false, Content = inside
        };
        var page = new StackPanel { Children = { first, second, panel } };
        var window = new Window { Width = 600, Height = 300, ClientWidth = 600, ClientHeight = 300, Content = page };
        await using var session = AutomationSession.InProcess(window);
        await session.WaitForIdleAsync();
        first.Focus();
        await session.PressKeysAsync("Ctrl+Tab");
        var closed = window.UIContext.Focus.Focused;
        panel.IsOpen = true;
        await session.WaitForIdleAsync();

        await session.PressKeysAsync("Tab");
        var tabbed = window.UIContext.Focus.Focused;
        await session.PressKeysAsync("Ctrl+Tab");
        var entered = window.UIContext.Focus.Focused;
        await session.PressKeysAsync("Ctrl+Tab");
        var back = window.UIContext.Focus.Focused;

        Assert.Multiple(() =>
        {
            Assert.That(closed, Is.SameAs(first), "a closed panel is not there");
            Assert.That(tabbed, Is.SameAs(second));
            Assert.That(entered, Is.SameAs(inside));
            Assert.That(back, Is.SameAs(second), "to the place it left");
        });
    }
}
