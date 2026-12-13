using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using NUnit.Framework;

namespace Adamantium.UI.Audio.Tests;

/// <summary>The keyboard's keys, and the notes it tells of.</summary>
[TestFixture]
public class PianoKeyboardTests
{
    [Test]
    public void ItHasAKeyForEachNote_CThreeToBFive()
    {
        var keyboard = new PianoKeyboard();

        Assert.That(keyboard.Keys, Has.Count.EqualTo(36));
        Assert.That(keyboard.Keys[0].Note, Is.EqualTo(48));
        Assert.That(keyboard.Keys[0].Label, Is.EqualTo("C3"));
        Assert.That(keyboard.Keys[1].IsBlack, Is.True);
        Assert.That(keyboard.Keys[1].Label, Is.Null);
        Assert.That(keyboard.Keys.Count(key => !key.IsBlack), Is.EqualTo(21));
    }

    // A black key at an end would hang half outside: the ends are widened to white keys.
    [Test]
    public void BlackEnds_AreWidenedToWhiteKeys()
    {
        var keyboard = new PianoKeyboard { LowestNote = 61, HighestNote = 66 };

        Assert.That(keyboard.Keys[0].Note, Is.EqualTo(60));
        Assert.That(keyboard.Keys[^1].Note, Is.EqualTo(67));
    }

    [Test]
    public void TheMiddleC_IsMarked_UntilAnotherIs()
    {
        var keyboard = new PianoKeyboard();

        Assert.That(keyboard.Keys.Single(key => key.IsMarked).Note, Is.EqualTo(60));

        keyboard.MarkedNote = 69;

        Assert.That(keyboard.Keys.Single(key => key.IsMarked).Note, Is.EqualTo(69));
    }

    [Test]
    public void APress_LightsTheKey_AndTellsOfItOnce()
    {
        var keyboard = new PianoKeyboard();
        var told = new List<string>();
        keyboard.NotePressed += (_, e) => told.Add(FormattableString.Invariant($"on {e.Note} {e.Velocity}"));
        keyboard.NoteReleased += (_, e) => told.Add($"off {e.Note}");

        keyboard.Press(60, 0.5);
        keyboard.Press(60, 0.9);
        keyboard.Release(60);
        keyboard.Release(60);

        Assert.That(told, Is.EqualTo(new[] { "on 60 0.5", "off 60" }));
        Assert.That(keyboard.Keys.Any(key => key.IsPressed), Is.False);
    }

    [Test]
    public void ANoteWithoutAKey_IsLeftAlone()
    {
        var keyboard = new PianoKeyboard();
        var told = 0;
        keyboard.NotePressed += (_, _) => told++;

        keyboard.Press(20, 1);

        Assert.That(told, Is.Zero);
    }

    // Keys held when the range changes would never be let go: they are, and told of.
    [Test]
    public void ANewRange_LetsTheHeldKeysGo()
    {
        var keyboard = new PianoKeyboard();
        var released = new List<int>();
        keyboard.NoteReleased += (_, e) => released.Add(e.Note);
        keyboard.Press(60, 1);

        keyboard.LowestNote = 36;

        Assert.That(released, Is.EqualTo(new[] { 60 }));
    }

    // The white keys side by side over the whole width, the black ones over the gaps between them.
    [Test]
    public void TheKeys_AreLaidOutAsAPianosAre()
    {
        var keyboard = new PianoKeyboard { LowestNote = 60, HighestNote = 64 };
        var panel = new PianoKeyPanel();
        foreach (var key in keyboard.Keys)
        {
            panel.Children.Add(key);
        }

        panel.Measure(new Size<double>(300, 90), force: true);
        panel.Arrange(new Rect(0, 0, 300, 90));

        // C, C#, D, D#, E: three white keys of 100.
        Assert.That(keyboard.Keys[0].ActualWidth, Is.EqualTo(100).Within(1e-9));
        Assert.That(keyboard.Keys[2].ActualHeight, Is.EqualTo(90).Within(1e-9));
        Assert.That(keyboard.Keys[1].ActualWidth, Is.EqualTo(60).Within(1e-9));
        Assert.That(keyboard.Keys[1].ActualHeight, Is.EqualTo(90 * 0.62).Within(1e-9));
        Assert.That(keyboard.Keys[1].ZIndex, Is.EqualTo(1));
    }

    [Test]
    public void AKey_IsAButtonCalledByItsNote_HeldWhileOn()
    {
        var keyboard = new PianoKeyboard();
        var key = keyboard.Keys.Single(k => k.Note == 61);
        var pressed = new List<double>();
        keyboard.NotePressed += (_, e) => pressed.Add(e.Velocity);

        var peer = key.GetAutomationPeer();
        ((IToggleProvider)peer).Toggle();

        Assert.That(peer.ControlType, Is.EqualTo(AutomationControlType.Button));
        Assert.That(peer.Name, Is.EqualTo("C#4"));
        Assert.That(((IToggleProvider)peer).ToggleState, Is.EqualTo(ToggleState.On));
        Assert.That(pressed, Is.EqualTo(new[] { PianoKeyboard.AutomationVelocity }));

        ((IToggleProvider)peer).Toggle();

        Assert.That(key.IsPressed, Is.False);
    }
}
