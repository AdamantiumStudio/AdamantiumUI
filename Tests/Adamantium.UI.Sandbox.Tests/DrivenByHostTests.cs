using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Automation;
using NUnit.Framework;

namespace Adamantium.UI.Sandbox.Tests;

/// <summary>The application driven a frame at a time by its host through RunOnce, as a page drives it: it starts, shows
/// its window, answers clicks and stops as when it runs its own loop.</summary>
[TestFixture]
[Category("Scenario")]
[NonParallelizable]
public class DrivenByHostTests
{
    [Test]
    public async Task AnApplicationDrivenByItsHost_AnswersAsWithItsOwnLoop()
    {
        await using var session = await AutomationSession.LaunchAsync(
            Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "Adamantium.UI.Sandbox.exe" : "Adamantium.UI.Sandbox"),
            new LaunchOptions
            {
                FreshData = true,
                VirtualDisplay = true,
                Environment =
                {
                    ["ADAM_DRIVEN_BY_HOST"] = "1",
                    ["ADAM_UI_FONT"] = "Content/SandboxContent/Fonts/RobotoFlex-Variable.ttf"
                }
            });

        await session.Find("id=GalleryTabs/id=Buttons").SelectAsync();
        var count = session.Find("id=ButtonsView/id=ClickCount");
        await count.WaitUntilAsync([new Expectation("name", "0")], TimeSpan.FromSeconds(20));
        await session.Find("id=ButtonsView/name=Add").ClickAsync();
        await session.Find("id=ButtonsView/name=Add").ClickAsync();
        var reached = await count.WaitUntilAsync([new Expectation("name", "2")], TimeSpan.FromSeconds(5));
        Assert.That(reached.Element.Name, Is.EqualTo("2"));

        // Its main window closed, it stops on the host's thread and the host's loop lets the process end.
        try
        {
            await session.Find("id=MainWindow").CloseAsync();
        }
        catch (AutomationException)
        {
            // The application may end before it answers; that it ended is what follows checks.
        }

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await session.Process.WaitForExitAsync(deadline.Token);

        Assert.That(session.Process.ExitCode, Is.Zero);
    }
}
