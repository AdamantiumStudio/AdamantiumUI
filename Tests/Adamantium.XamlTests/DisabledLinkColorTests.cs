using System.Threading.Tasks;
using Adamantium.MVVM;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A link whose command cannot run has the color of disabled text, and the accent again once it can.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class DisabledLinkColorTests<TTheme> where TTheme : Theme, new()
{
    [Test]
    public async Task ALink_IsDim_WhileItsCommandCannotRun()
    {
        var application = HeadlessApplication.Start<TTheme>();
        var canRun = false;
        var command = new AdamantiumCommand(() => { }, () => canRun);
        var link = new Hyperlink { Command = command };
        link.Inlines.Add(new Run { Text = "Send again" });
        var text = new TextBlock();
        text.Inlines.Add(link);
        await using var session = AutomationSession.InProcess(
            new Window { Width = 300, Height = 100, ClientWidth = 300, ClientHeight = 100, Content = text });
        await session.WaitForIdleAsync();
        var dim = link.Foreground;

        canRun = true;
        command.RaiseCanExecuteChanged();
        await session.WaitForIdleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(dim, Is.SameAs(application.ResourceManager.FindResource("TextFillColorDisabled") as Brush));
            Assert.That(link.Foreground, Is.SameAs(application.ThemeManager.CurrentTheme.AccentFillColorDefault));
        });
    }
}
