using System.Collections.Generic;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A key held says it repeats from its first repeat on: the event tells of its own press, not the one before.
/// </summary>
[TestFixture]
[NonParallelizable]
public class KeyRepeatTests
{
    private IInputComponent _focusBefore;

    [SetUp]
    public void RememberTheFocus() => _focusBefore = TreeLoop.Context.Keyboard.FocusedComponent;

    [TearDown]
    public void GiveTheFocusBack() => TreeLoop.Context.Keyboard.SetFocusedElement(_focusBefore);

    [Test]
    public void AKeyHeld_RepeatsFromItsFirstRepeat()
    {
        var device = TreeLoop.Context.Keyboard;
        var target = new Border();
        var repeats = new List<bool>();
        target.KeyDown += (_, e) => repeats.Add(e.IsRepeated);
        device.SetFocusedElement(target);

        Press(device, KeyState.Up, RawKeyboardEventType.KeyDown);
        Press(device, KeyState.Down, RawKeyboardEventType.KeyDown);
        Press(device, KeyState.Down, RawKeyboardEventType.KeyDown);
        Press(device, KeyState.Down, RawKeyboardEventType.KeyUp);

        Assert.That(repeats, Is.EqualTo(new[] { false, true, true }));
    }

    private static void Press(KeyboardDevice device, KeyState previous, RawKeyboardEventType type) =>
        device.ProcessEvent(new RawKeyboardEventArgs(Key.Q, type, new KeyPressInfo { PreviousState = previous },
            InputModifiers.None, 0));
}
