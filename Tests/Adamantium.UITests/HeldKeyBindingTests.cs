using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Extensions;
using Adamantium.UI.Input;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A key binding with a released command holds its key: that runs when the key is let go or the window is left,
/// and the key repeating runs nothing again.</summary>
[TestFixture]
public class HeldKeyBindingTests
{
    [Test]
    public void AHeldKeyElsewhereInTheWindow_RunsOnce_AndItsReleasedCommandWhenLetGo()
    {
        var (window, field, side) = Layout();
        var ran = new List<string>();
        side.InputBindings.Add(Held(ran, "Z", 60));
        Settle(window);
        FocusManager.Focus(field);

        var down = Raise(window, Key.Z, KeyState.Up, RawKeyboardEventType.KeyDown);
        var repeated = Raise(window, Key.Z, KeyState.Down, RawKeyboardEventType.KeyDown);
        Raise(window, Key.Z, KeyState.Down, RawKeyboardEventType.KeyDown);
        var afterRepeats = ran.Count;
        Raise(window, Key.Z, KeyState.Down, RawKeyboardEventType.KeyUp);

        Assert.Multiple(() =>
        {
            Assert.That((down, repeated), Is.EqualTo((true, true)), "the key and its repeats are the binding's");
            Assert.That(afterRepeats, Is.EqualTo(1));
            Assert.That(ran, Is.EqualTo(new[] { "down 60", "up 60" }));
        });
    }

    [Test]
    public void AHeldKeyAroundTheFocus_RunsOnce_AndItsReleasedCommandWhenLetGo()
    {
        var (window, field, _) = Layout();
        var ran = new List<string>();
        ((StackPanel)field.VisualParent).InputBindings.Add(Held(ran, "S", 61));
        Settle(window);
        FocusManager.Focus(field);

        Raise(window, Key.S, KeyState.Up, RawKeyboardEventType.KeyDown);
        var repeated = Raise(window, Key.S, KeyState.Down, RawKeyboardEventType.KeyDown);
        Raise(window, Key.S, KeyState.Down, RawKeyboardEventType.KeyUp);

        Assert.Multiple(() =>
        {
            Assert.That(repeated, Is.True);
            Assert.That(ran, Is.EqualTo(new[] { "down 61", "up 61" }));
        });
    }

    [Test]
    public void TwoKeysHeldAtOnce_AreLetGoEachByItsOwnKey()
    {
        var (window, field, side) = Layout();
        var ran = new List<string>();
        side.InputBindings.Add(Held(ran, "Z", 60));
        side.InputBindings.Add(Held(ran, "X", 62));
        Settle(window);
        FocusManager.Focus(field);

        Raise(window, Key.Z, KeyState.Up, RawKeyboardEventType.KeyDown);
        Raise(window, Key.X, KeyState.Up, RawKeyboardEventType.KeyDown);
        Raise(window, Key.Z, KeyState.Down, RawKeyboardEventType.KeyUp);
        Raise(window, Key.X, KeyState.Down, RawKeyboardEventType.KeyUp);

        Assert.That(ran, Is.EqualTo(new[] { "down 60", "down 62", "up 60", "up 62" }));
    }

    [Test]
    public void TheWindowLeft_LetsGoOfTheKeysHeldInIt_Once()
    {
        var (window, field, side) = Layout();
        var ran = new List<string>();
        side.InputBindings.Add(Held(ran, "Z", 60));
        Settle(window);
        FocusManager.Focus(field);

        Raise(window, Key.Z, KeyState.Up, RawKeyboardEventType.KeyDown);
        FocusManager.LeaveWindow(window);
        var whenLeft = ran.Count;
        Raise(window, Key.Z, KeyState.Down, RawKeyboardEventType.KeyUp);

        Assert.Multiple(() =>
        {
            Assert.That(whenLeft, Is.EqualTo(2), "let go as the window is left");
            Assert.That(ran, Is.EqualTo(new[] { "down 60", "up 60" }));
        });
    }

    [Test]
    public void AKeyWithNoReleasedCommand_StillRunsAsItRepeats()
    {
        var (window, field, _) = Layout();
        var ran = 0;
        ((StackPanel)field.VisualParent).InputBindings.Add(new KeyBinding(new AdamantiumCommand(() => ran++),
            KeyGesture.Parse("Q")));
        Settle(window);
        FocusManager.Focus(field);

        Raise(window, Key.Q, KeyState.Up, RawKeyboardEventType.KeyDown);
        Raise(window, Key.Q, KeyState.Down, RawKeyboardEventType.KeyDown);
        Raise(window, Key.Q, KeyState.Down, RawKeyboardEventType.KeyUp);

        Assert.That(ran, Is.EqualTo(2));
    }

    [Test]
    public void AKeyDownAgainWithNoUpHeard_LetsTheHoldBeforeGoFirst()
    {
        var (window, field, side) = Layout();
        var ran = new List<string>();
        side.InputBindings.Add(Held(ran, "Z", 60));
        Settle(window);
        FocusManager.Focus(field);

        Raise(window, Key.Z, KeyState.Up, RawKeyboardEventType.KeyDown);
        Raise(window, Key.Z, KeyState.Up, RawKeyboardEventType.KeyDown);
        Raise(window, Key.Z, KeyState.Down, RawKeyboardEventType.KeyUp);

        Assert.That(ran, Is.EqualTo(new[] { "down 60", "up 60", "down 60", "up 60" }));
    }

    [Test]
    public void TheReleasedCommand_GetsTheParameterOfThePress()
    {
        var (window, field, side) = Layout();
        var ran = new List<string>();
        var binding = Held(ran, "Z", 60);
        side.InputBindings.Add(binding);
        Settle(window);
        FocusManager.Focus(field);

        Raise(window, Key.Z, KeyState.Up, RawKeyboardEventType.KeyDown);
        binding.CommandParameter = 72;
        Raise(window, Key.Z, KeyState.Down, RawKeyboardEventType.KeyUp);

        Assert.That(ran, Is.EqualTo(new[] { "down 60", "up 60" }));
    }

    [Test]
    public void AKeyLetGoWithTheFocusInAPopupOfTheWindow_IsLetGo()
    {
        var (window, field, side) = Layout();
        var ran = new List<string>();
        side.InputBindings.Add(Held(ran, "Z", 60));
        Settle(window);
        FocusManager.Focus(field);
        Raise(window, Key.Z, KeyState.Up, RawKeyboardEventType.KeyDown);

        var inPopup = new Button();
        window.ShowOverlayWindow(new OverlayWindow { Content = inPopup });
        Settle(window);
        window.PopupLayer.UpdateLayout(new Size<double>(400, 300));
        Settle(window);
        FocusManager.Focus(inPopup);
        var focused = window.UIContext.Focus.Focused;
        Raise(window, Key.Z, KeyState.Down, RawKeyboardEventType.KeyUp);

        Assert.Multiple(() =>
        {
            Assert.That(focused, Is.SameAs(inPopup));
            Assert.That(ran, Is.EqualTo(new[] { "down 60", "up 60" }));
        });
    }

    [Test]
    public void APressTakingTheFocusedElementAway_IsStillLetGo()
    {
        var (window, field, _) = Layout();
        var holder = (StackPanel)field.VisualParent;
        var ran = new List<string>();
        holder.InputBindings.Add(new KeyBinding
        {
            Gesture = KeyGesture.Parse("Z"),
            Command = new AdamantiumCommand(() =>
            {
                ran.Add("down");
                holder.Children.Remove(field);
            }),
            ReleasedCommand = new AdamantiumCommand(() => ran.Add("up")),
        });
        Settle(window);
        FocusManager.Focus(field);

        Raise(window, Key.Z, KeyState.Up, RawKeyboardEventType.KeyDown);
        Settle(window);
        Raise(window, Key.Z, KeyState.Down, RawKeyboardEventType.KeyUp);

        Assert.That(ran, Is.EqualTo(new[] { "down", "up" }));
    }

    [Test]
    public void AHeldBindingThatCouldNotRun_LeavesTheRepeatsToTheNextBinding()
    {
        var (window, field, _) = Layout();
        var holder = (StackPanel)field.VisualParent;
        var other = 0;
        holder.InputBindings.Add(new KeyBinding
        {
            Gesture = KeyGesture.Parse("Z"),
            Command = new AdamantiumCommand(() => { }, () => false),
            ReleasedCommand = new AdamantiumCommand(() => { }),
        });
        holder.InputBindings.Add(new KeyBinding(new AdamantiumCommand(() => other++), KeyGesture.Parse("Z")));
        Settle(window);
        FocusManager.Focus(field);

        Raise(window, Key.Z, KeyState.Up, RawKeyboardEventType.KeyDown);
        Raise(window, Key.Z, KeyState.Down, RawKeyboardEventType.KeyDown);
        Raise(window, Key.Z, KeyState.Down, RawKeyboardEventType.KeyUp);

        Assert.That(other, Is.EqualTo(2));
    }

    [Test]
    public void TheKeyboardLeavingTheWindowAnyWay_LetsGoOfItsHeldKeys()
    {
        var (window, field, side) = Layout();
        var ran = new List<string>();
        side.InputBindings.Add(Held(ran, "Z", 60));
        Settle(window);
        FocusManager.Focus(field);

        Raise(window, Key.Z, KeyState.Up, RawKeyboardEventType.KeyDown);
        window.UIContext.Focus.LeaveWindow(window);

        Assert.That(ran, Is.EqualTo(new[] { "down 60", "up 60" }));
    }

    [Test]
    public void APressThatTakesTheWindowFromTheKeyboard_IsLetGoAtOnce()
    {
        var (window, field, side) = Layout();
        var ran = new List<string>();
        side.InputBindings.Add(new KeyBinding
        {
            Gesture = KeyGesture.Parse("Z"),
            Command = new AdamantiumCommand(() =>
            {
                ran.Add("down");
                window.UIContext.Focus.LeaveWindow(window);
            }),
            ReleasedCommand = new AdamantiumCommand(() => ran.Add("up")),
        });
        Settle(window);
        FocusManager.Focus(field);

        Raise(window, Key.Z, KeyState.Up, RawKeyboardEventType.KeyDown);
        var afterPress = ran.ToArray();
        Raise(window, Key.Z, KeyState.Down, RawKeyboardEventType.KeyUp);

        Assert.Multiple(() =>
        {
            Assert.That(afterPress, Is.EqualTo(new[] { "down", "up" }));
            Assert.That(ran, Is.EqualTo(new[] { "down", "up" }), "let go once");
        });
    }

    private static KeyBinding Held(List<string> ran, string gesture, int note) => new()
    {
        Gesture = KeyGesture.Parse(gesture),
        CommandParameter = note,
        Command = new AdamantiumCommand<int>(value => ran.Add("down " + value)),
        ReleasedCommand = new AdamantiumCommand<int>(value => ran.Add("up " + value)),
    };

    private static bool Raise(Window window, Key key, KeyState before, RawKeyboardEventType type)
    {
        var raw = new RawKeyboardEventArgs(key, type, new KeyPressInfo { PreviousState = before }, InputModifiers.None, 0);
        window.UIContext.Keyboard.ProcessEvent(raw, window);
        return raw.IsHandled;
    }

    private static (Window Window, Button Field, StackPanel Side) Layout()
    {
        var field = new Button();
        var side = new StackPanel { Children = { new Button() } };
        var window = new Window
        {
            Width = 400, Height = 300,
            UIContext = IUIContext.Create(new Adamantium.UI.Core.Dispatcher.UIDispatcher(), null, null, new DragSession()),
            Content = new StackPanel { Children = { new StackPanel { Children = { field } }, side } }
        };
        Settle(window);
        return (window, field, side);
    }

    private static void Settle(Window window)
    {
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(window);
        }
    }
}
