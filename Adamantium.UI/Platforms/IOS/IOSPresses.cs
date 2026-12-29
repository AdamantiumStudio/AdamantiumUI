using System;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The keys of a keyboard attached to the device, pressed in one window, as keys of its elements; main thread.
/// </summary>
internal sealed class IOSPresses(IWindow window, IUIContext context, IOSInput input, IOSKeyRepeat repeat,
    IOSTextInput text)
{
    // UIKeyboardHIDUsageKeyboardEscape.
    private const uint EscapeUsage = 0x29;

    /// <summary>A key (<see cref="UIKey"/>) goes down; true when it is for the system, alone or too.</summary>
    internal bool Press(IntPtr key)
    {
        if (key == IntPtr.Zero)
        {
            return true;
        }

        var usage = UIKey.UsageOf(key);
        var flags = UIKey.ModifierFlagsOf(key);
        if (IOSKeys.SwitchesLanguage(usage, flags))
        {
            return true;
        }

        var isModifier = IOSKeys.IsModifier(usage);
        var isShortcut = !isModifier && (flags & (UIKeyModifierFlags.Command | UIKeyModifierFlags.Control)) != 0;
        if (!isModifier)
        {
            // Only the key pressed last repeats.
            repeat.Stop();
        }

        if (isShortcut)
        {
            // Not for the input method: what is composed is typed first.
            text.Leave();
        }
        else if (text.IsComposing && !isModifier)
        {
            // The input method works on what is composed.
            return true;
        }

        var pressed = input.Press(usage, UIKey.PlainCharactersOf(key));
        Report(pressed, usage, input.Read(flags), isDown: true, isRepeated: false);
        if (isModifier)
        {
            // Caps Lock may switch the language, and what is typed next is typed with the others.
            return true;
        }

        if (text.TakesText && IOSKeys.Types(usage) && !isShortcut)
        {
            return true;
        }

        text.ForgetTyped();
        repeat.Start(usage, () => Report(pressed, usage, input.Modifiers, isDown: true, isRepeated: true));
        return false;
    }

    internal void Release(IntPtr key)
    {
        if (key == IntPtr.Zero)
        {
            return;
        }

        var usage = UIKey.UsageOf(key);
        repeat.Stop(usage);
        if (input.TryRelease(usage, out var released))
        {
            Report(released, usage, input.Read(UIKey.ModifierFlagsOf(key)), isDown: false, isRepeated: false);
        }
    }

    /// <summary>Escape pressed and let go of, which VoiceOver has a gesture for.</summary>
    internal void PressEscape()
    {
        text.Leave();
        Report(Key.Escape, EscapeUsage, InputModifiers.None, isDown: true, isRepeated: false);
        Report(Key.Escape, EscapeUsage, InputModifiers.None, isDown: false, isRepeated: false);
    }

    private void Report(Key key, uint usage, InputModifiers modifiers, bool isDown, bool isRepeated)
    {
        var time = unchecked((uint)Environment.TickCount64);
        var press = new KeyPressInfo
        {
            PreviousState = isDown && !isRepeated ? KeyState.Up : KeyState.Down,
            CurrentState = isDown ? KeyState.Down : KeyState.Up,
            RepeatCount = 1,
            PhysicalKey = IOSKeys.PlaceOf(usage),
            PressTime = time
        };
        var told = new RawKeyboardEventArgs(key,
            isDown ? RawKeyboardEventType.KeyDown : RawKeyboardEventType.KeyUp, press, modifiers, time);
        context.Dispatcher.Post(() =>
        {
            if (!window.IsClosed)
            {
                context.Keyboard.ProcessEvent(told, window);
            }
        });
    }
}
