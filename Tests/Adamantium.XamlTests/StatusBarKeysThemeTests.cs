using Adamantium.MVVM;
using System.Linq;
using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The fields of a status bar that act are one stop for Tab, the arrows go from one to the next, and Enter
/// does what a press does; a press leaves the focus where it was.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class StatusBarKeysThemeTests<TTheme> where TTheme : Theme, new()
{
    [Test]
    public async Task TheKeyboard_ReachesTheFieldsThatAct()
    {
        var ran = 0;
        var telling = new StatusBarItem { Content = "Ready" };
        var line = new StatusBarItem { Content = "Ln 1", Command = new AdamantiumCommand(() => { }) };
        var ending = new StatusBarItem { Content = "CRLF", Command = new AdamantiumCommand(() => ran++) };
        var text = new TextBox { Width = 200 };
        var bar = new StatusBar { Items = { telling, line, ending } };
        await using var session = await ShowAsync(new StackPanel { Children = { text, bar } });
        text.Focus();

        await session.PressKeysAsync("Tab");
        var first = text.UIContext.Focus.Focused;
        await session.PressKeysAsync("Right");
        var second = text.UIContext.Focus.Focused;
        await session.PressKeysAsync("Enter");
        await session.PressKeysAsync("Tab");
        var after = text.UIContext.Focus.Focused;

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.SameAs(line), "past the field that only tells");
            Assert.That(second, Is.SameAs(ending));
            Assert.That(ran, Is.EqualTo(1));
            Assert.That(after, Is.SameAs(text), "one stop, not one a field");
        });
    }

    [Test]
    public async Task APress_LeavesTheFocusInTheText()
    {
        var ran = 0;
        var field = new StatusBarItem { Content = "CRLF", Command = new AdamantiumCommand(() => ran++) };
        AutomationProperties.SetAutomationId(field, "Ending");
        var text = new TextBox { Width = 200 };
        var bar = new StatusBar { Items = { field } };
        await using var session = await ShowAsync(new StackPanel { Children = { text, bar } });
        text.Focus();

        await session.Find(By.Id("Ending")).ClickAsync();

        Assert.That(ran, Is.EqualTo(1));
        Assert.That(text.UIContext.Focus.Focused, Is.SameAs(text));
    }

    private static async Task<AutomationSession> ShowAsync(IUIComponent content)
    {
        HeadlessApplication.Start<TTheme>();
        var session = AutomationSession.InProcess(
            new Window { Width = 700, Height = 500, ClientWidth = 700, ClientHeight = 500, Content = content });
        await session.WaitForIdleAsync();
        return session;
    }
}
