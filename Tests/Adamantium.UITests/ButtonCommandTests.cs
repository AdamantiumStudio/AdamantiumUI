using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Core;
using NUnit.Framework;

namespace Adamantium.UITests;

// Buttons follow their command's CanExecute (ButtonBase, so the whole button family does).
[TestFixture]
public class ButtonCommandTests
{
    [Test]
    public void AButtonIsDisabledWhileItsCommandSaysNo()
    {
        var command = new SwitchableCommand();
        var button = new Button { Command = command };

        Assert.That(button.IsEnabled, Is.False, "the command says no from the start");

        command.CanRun = true;
        Assert.That(button.IsEnabled, Is.True, "and the button follows it without being touched");

        command.CanRun = false;
        Assert.That(button.IsEnabled, Is.False, "both ways");
    }

    [Test]
    public void ChangingTheCommand_DropsTheOldOne()
    {
        var first = new SwitchableCommand { CanRun = true };
        var second = new SwitchableCommand();
        var button = new Button { Command = first };

        button.Command = second;
        Assert.That(button.IsEnabled, Is.False, "the button answers to the command it has now");

        first.CanRun = false;   // the old one must no longer be able to move it
        second.CanRun = true;

        Assert.That(button.IsEnabled, Is.True, "and only to that one");
    }

    // A view model's command lives as long as the application: it held something of every button it ever had.
    [Test]
    public void ADiscardedButton_LetsGoOfItsCommand()
    {
        var command = new SwitchableCommand { CanRun = true };
        var button = new Button { UIContext = TreeLoop.Context, Command = command };
        Assume.That(command.IsListenedTo, Is.True);

        DiscardedVisuals.Publish(new IFundamentalUIComponent[] { button });
        TreeLoop.Discards.Drain(int.MaxValue);

        Assert.That(command.IsListenedTo, Is.False);
    }

    /// <summary>The parameter is part of the question: a command that answers per-argument has to be re-asked when the
    /// argument changes, not only when the command does.</summary>
    [Test]
    public void ChangingTheParameter_ReAsksTheCommand()
    {
        var command = new SwitchableCommand { CanRun = true };
        var button = new Button { Command = command, CommandParameter = "a" };

        command.CanRun = false;
        button.CommandParameter = "b";

        Assert.That(button.IsEnabled, Is.False);
    }

    /// <summary>A disabled button does not run its command - the click path checks the same answer the look shows, so
    /// the two cannot disagree.</summary>
    [Test]
    public void ADisabledButtonDoesNotRun()
    {
        var command = new SwitchableCommand();
        var button = new Button { Command = command };

        button.PerformClick();
        Assert.That(command.Runs, Is.Zero);

        command.CanRun = true;
        button.PerformClick();
        Assert.That(command.Runs, Is.EqualTo(1));
    }
}
