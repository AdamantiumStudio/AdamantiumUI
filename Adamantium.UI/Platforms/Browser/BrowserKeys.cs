using System.Collections.Generic;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>The keys a page names - <c>code</c> by its place on the keyboard, <c>key</c> by what it types - as ours.
/// </summary>
internal static class BrowserKeys
{
    private const uint KeyboardPage = 0x0007_0000;

    private static readonly Dictionary<string, (Key Key, uint Usage)> Places = new()
    {
        ["Digit1"] = (Key.D1, 0x1E), ["Digit2"] = (Key.D2, 0x1F), ["Digit3"] = (Key.D3, 0x20),
        ["Digit4"] = (Key.D4, 0x21), ["Digit5"] = (Key.D5, 0x22), ["Digit6"] = (Key.D6, 0x23),
        ["Digit7"] = (Key.D7, 0x24), ["Digit8"] = (Key.D8, 0x25), ["Digit9"] = (Key.D9, 0x26),
        ["Digit0"] = (Key.D0, 0x27), ["Enter"] = (Key.Enter, 0x28), ["Escape"] = (Key.Escape, 0x29),
        ["Backspace"] = (Key.BackSpace, 0x2A), ["Tab"] = (Key.Tab, 0x2B), ["Space"] = (Key.Space, 0x2C),
        ["Minus"] = (Key.OemMinus, 0x2D), ["Equal"] = (Key.OemPlus, 0x2E),
        ["BracketLeft"] = (Key.OemOpenBrackets, 0x2F), ["BracketRight"] = (Key.OemCloseBrackets, 0x30),
        ["Backslash"] = (Key.OemPipe, 0x31), ["Semicolon"] = (Key.OemSemicolon, 0x33),
        ["Quote"] = (Key.OemQuotes, 0x34), ["Backquote"] = (Key.OemTilde, 0x35), ["Comma"] = (Key.OemComma, 0x36),
        ["Period"] = (Key.OemPeriod, 0x37), ["Slash"] = (Key.OemQuestion, 0x38), ["CapsLock"] = (Key.CapsLock, 0x39),
        ["PrintScreen"] = (Key.PrintScreen, 0x46), ["ScrollLock"] = (Key.ScrollLock, 0x47),
        ["Pause"] = (Key.Pause, 0x48), ["Insert"] = (Key.Insert, 0x49), ["Home"] = (Key.Home, 0x4A),
        ["PageUp"] = (Key.PageUp, 0x4B), ["Delete"] = (Key.Delete, 0x4C), ["End"] = (Key.End, 0x4D),
        ["PageDown"] = (Key.PageDown, 0x4E), ["ArrowRight"] = (Key.RightArrow, 0x4F),
        ["ArrowLeft"] = (Key.LeftArrow, 0x50), ["ArrowDown"] = (Key.DownArrow, 0x51),
        ["ArrowUp"] = (Key.UpArrow, 0x52), ["NumLock"] = (Key.NumLock, 0x53),
        ["NumpadDivide"] = (Key.NumPadDivide, 0x54), ["NumpadMultiply"] = (Key.NumPadMultiply, 0x55),
        ["NumpadSubtract"] = (Key.NumPadSubtract, 0x56), ["NumpadAdd"] = (Key.NumPadAdd, 0x57),
        ["NumpadEnter"] = (Key.Enter, 0x58), ["Numpad1"] = (Key.NumPad1, 0x59), ["Numpad2"] = (Key.NumPad2, 0x5A),
        ["Numpad3"] = (Key.NumPad3, 0x5B), ["Numpad4"] = (Key.NumPad4, 0x5C), ["Numpad5"] = (Key.NumPad5, 0x5D),
        ["Numpad6"] = (Key.NumPad6, 0x5E), ["Numpad7"] = (Key.NumPad7, 0x5F), ["Numpad8"] = (Key.NumPad8, 0x60),
        ["Numpad9"] = (Key.NumPad9, 0x61), ["Numpad0"] = (Key.NumPad0, 0x62),
        ["NumpadDecimal"] = (Key.NumPadDecimal, 0x63), ["IntlBackslash"] = (Key.OemBackSlash, 0x64),
        ["ContextMenu"] = (Key.Apps, 0x65), ["AudioVolumeMute"] = (Key.VolumeMute, 0x7F),
        ["AudioVolumeUp"] = (Key.VolumeUp, 0x80), ["AudioVolumeDown"] = (Key.VolumeDown, 0x81),
        ["ControlLeft"] = (Key.LeftCtrl, 0xE0), ["ShiftLeft"] = (Key.LeftShift, 0xE1),
        ["AltLeft"] = (Key.LeftAlt, 0xE2), ["MetaLeft"] = (Key.LeftWin, 0xE3), ["ControlRight"] = (Key.RightCtrl, 0xE4),
        ["ShiftRight"] = (Key.RightShift, 0xE5), ["AltRight"] = (Key.RightAlt, 0xE6),
        ["MetaRight"] = (Key.RightWin, 0xE7)
    };

    /// <summary>The key pressed: a letter or a sign where the layout has it, any other by its place. A layout of no
    /// Latin letters has them by place, so the shortcuts stay.</summary>
    public static Key KeyOf(string code, string key)
    {
        var place = PlaceOf(code).Key;
        if (code.StartsWith("Numpad"))
        {
            // With Num Lock off, a digit is the arrow or the jump printed under it.
            return key.Length > 1 && PlaceOf(key).Key is var moved and not Key.None ? moved : place;
        }

        var isLetterOrSign = place is >= Key.A and <= Key.Z or >= Key.OemSemicolon and <= Key.OemTilde
            or >= Key.OemOpenBrackets and <= Key.OemQuotes;
        if (isLetterOrSign && key.Length == 1 && Named(key[0]) is var named and not Key.None)
        {
            return named;
        }

        // A phone's keyboard names no place.
        return place == Key.None ? PlaceOf(key).Key : place;
    }

    /// <summary>The HID usage of the key at a place, its page with it; 0 for one with none.</summary>
    public static uint UsageOf(string code) => PlaceOf(code).Usage is var usage and > 0 ? KeyboardPage | usage : 0;

    private static (Key Key, uint Usage) PlaceOf(string code)
    {
        if (code.Length == 4 && code.StartsWith("Key") && code[3] is >= 'A' and <= 'Z' and var letter)
        {
            return (Key.A + (uint)(letter - 'A'), 0x04 + (uint)(letter - 'A'));
        }

        if (code.Length is 2 or 3 && code[0] == 'F' && uint.TryParse(code[1..], out var number) &&
            number is > 0 and < 25)
        {
            return (Key.F1 + (number - 1), number <= 12 ? 0x39 + number : 0x5B + number);
        }

        return Places.GetValueOrDefault(code);
    }

    private static Key Named(char typed) => char.ToLowerInvariant(typed) switch
    {
        >= 'a' and <= 'z' and var letter => Key.A + (uint)(letter - 'a'),
        ';' => Key.OemSemicolon,
        '=' or '+' => Key.OemPlus,
        ',' => Key.OemComma,
        '-' => Key.OemMinus,
        '.' => Key.OemPeriod,
        '/' => Key.OemQuestion,
        '`' => Key.OemTilde,
        '[' => Key.OemOpenBrackets,
        '\\' => Key.OemPipe,
        ']' => Key.OemCloseBrackets,
        '\'' => Key.OemQuotes,
        _ => Key.None
    };
}
