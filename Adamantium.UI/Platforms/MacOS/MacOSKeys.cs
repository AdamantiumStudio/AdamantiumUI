using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.MacOS;

/// <summary>Mac virtual key codes (kVK_*, by position on an ANSI keyboard) to keys and to the HID usage of the
/// physical key.</summary>
public static class MacOSKeys
{
    private const uint KeyboardPage = 0x0007_0000;

    private static readonly Dictionary<ushort, (Key Key, uint Usage)> Keys = new()
    {
        [0x00] = (Key.A, 0x04), [0x0B] = (Key.B, 0x05), [0x08] = (Key.C, 0x06), [0x02] = (Key.D, 0x07),
        [0x0E] = (Key.E, 0x08), [0x03] = (Key.F, 0x09), [0x05] = (Key.G, 0x0A), [0x04] = (Key.H, 0x0B),
        [0x22] = (Key.I, 0x0C), [0x26] = (Key.J, 0x0D), [0x28] = (Key.K, 0x0E), [0x25] = (Key.L, 0x0F),
        [0x2E] = (Key.M, 0x10), [0x2D] = (Key.N, 0x11), [0x1F] = (Key.O, 0x12), [0x23] = (Key.P, 0x13),
        [0x0C] = (Key.Q, 0x14), [0x0F] = (Key.R, 0x15), [0x01] = (Key.S, 0x16), [0x11] = (Key.T, 0x17),
        [0x20] = (Key.U, 0x18), [0x09] = (Key.V, 0x19), [0x0D] = (Key.W, 0x1A), [0x07] = (Key.X, 0x1B),
        [0x10] = (Key.Y, 0x1C), [0x06] = (Key.Z, 0x1D),
        [0x12] = (Key.D1, 0x1E), [0x13] = (Key.D2, 0x1F), [0x14] = (Key.D3, 0x20), [0x15] = (Key.D4, 0x21),
        [0x17] = (Key.D5, 0x22), [0x16] = (Key.D6, 0x23), [0x1A] = (Key.D7, 0x24), [0x1C] = (Key.D8, 0x25),
        [0x19] = (Key.D9, 0x26), [0x1D] = (Key.D0, 0x27),
        [0x24] = (Key.Enter, 0x28), [0x35] = (Key.Escape, 0x29), [0x33] = (Key.BackSpace, 0x2A),
        [0x30] = (Key.Tab, 0x2B), [0x31] = (Key.Space, 0x2C), [0x1B] = (Key.OemMinus, 0x2D),
        [0x18] = (Key.OemPlus, 0x2E), [0x21] = (Key.OemOpenBrackets, 0x2F), [0x1E] = (Key.OemCloseBrackets, 0x30),
        [0x2A] = (Key.OemPipe, 0x31), [0x29] = (Key.OemSemicolon, 0x33), [0x27] = (Key.OemQuotes, 0x34),
        [0x32] = (Key.OemTilde, 0x35), [0x2B] = (Key.OemComma, 0x36), [0x2F] = (Key.OemPeriod, 0x37),
        [0x2C] = (Key.OemQuestion, 0x38), [0x39] = (Key.CapsLock, 0x39), [0x0A] = (Key.OemBackSlash, 0x64),
        [0x7A] = (Key.F1, 0x3A), [0x78] = (Key.F2, 0x3B), [0x63] = (Key.F3, 0x3C), [0x76] = (Key.F4, 0x3D),
        [0x60] = (Key.F5, 0x3E), [0x61] = (Key.F6, 0x3F), [0x62] = (Key.F7, 0x40), [0x64] = (Key.F8, 0x41),
        [0x65] = (Key.F9, 0x42), [0x6D] = (Key.F10, 0x43), [0x67] = (Key.F11, 0x44), [0x6F] = (Key.F12, 0x45),
        [0x69] = (Key.F13, 0x68), [0x6B] = (Key.F14, 0x69), [0x71] = (Key.F15, 0x6A), [0x6A] = (Key.F16, 0x6B),
        [0x40] = (Key.F17, 0x6C), [0x4F] = (Key.F18, 0x6D), [0x50] = (Key.F19, 0x6E), [0x5A] = (Key.F20, 0x6F),
        [0x72] = (Key.Insert, 0x49), [0x73] = (Key.Home, 0x4A), [0x74] = (Key.PageUp, 0x4B),
        [0x75] = (Key.Delete, 0x4C), [0x77] = (Key.End, 0x4D), [0x79] = (Key.PageDown, 0x4E),
        [0x7C] = (Key.RightArrow, 0x4F), [0x7B] = (Key.LeftArrow, 0x50), [0x7D] = (Key.DownArrow, 0x51),
        [0x7E] = (Key.UpArrow, 0x52), [0x47] = (Key.NumLock, 0x53),
        [0x4B] = (Key.NumPadDivide, 0x54), [0x43] = (Key.NumPadMultiply, 0x55), [0x4E] = (Key.NumPadSubtract, 0x56),
        [0x45] = (Key.NumPadAdd, 0x57), [0x4C] = (Key.Enter, 0x58), [0x41] = (Key.NumPadDecimal, 0x63),
        [0x52] = (Key.NumPad0, 0x62), [0x53] = (Key.NumPad1, 0x59), [0x54] = (Key.NumPad2, 0x5A),
        [0x55] = (Key.NumPad3, 0x5B), [0x56] = (Key.NumPad4, 0x5C), [0x57] = (Key.NumPad5, 0x5D),
        [0x58] = (Key.NumPad6, 0x5E), [0x59] = (Key.NumPad7, 0x5F), [0x5B] = (Key.NumPad8, 0x60),
        [0x5C] = (Key.NumPad9, 0x61),
        [0x4A] = (Key.VolumeMute, 0x7F), [0x48] = (Key.VolumeUp, 0x80), [0x49] = (Key.VolumeDown, 0x81),
        [0x3B] = (Key.LeftWin, 0xE0), [0x38] = (Key.LeftShift, 0xE1), [0x3A] = (Key.LeftAlt, 0xE2),
        [0x37] = (Key.LeftCtrl, 0xE3), [0x3E] = (Key.RightWin, 0xE4), [0x3C] = (Key.RightShift, 0xE5),
        [0x3D] = (Key.RightAlt, 0xE6), [0x36] = (Key.RightCtrl, 0xE7),
    };

    /// <summary>The key at <paramref name="keyCode"/>: Command is Control's role here and Control the Windows key's,
    /// so the shortcuts written with Control are Mac's own; None for a code with no key.</summary>
    internal static Key ToKey(ushort keyCode) => Keys.TryGetValue(keyCode, out var key) ? key.Key : Key.None;

    /// <summary>The keys of letters and signs where the keyboard layout has them, as on Windows, given the character it has
    /// on each; every other key goes by position. No key is at two places: one the layout has a letter of its own on takes
    /// the key of its position, or, that one being elsewhere, one that is nowhere.</summary>
    internal static Dictionary<ushort, Key> InLayout(Func<ushort, char> characterOf)
    {
        var places = Keys.Where(entry => IsLetterOrSign(entry.Value.Key)).Select(entry => entry.Key).Order().ToList();
        var inLayout = new Dictionary<ushort, Key>();
        var given = new HashSet<Key>();
        foreach (var place in places)
            Give(place, Named(characterOf(place)));
        foreach (var place in places)
            Give(place, ToKey(place));
        foreach (var place in places)
        {
            foreach (var other in places)
                Give(place, ToKey(other));
        }

        return inLayout;

        void Give(ushort place, Key key)
        {
            if (key != Key.None && !inLayout.ContainsKey(place) && given.Add(key))
                inLayout.Add(place, key);
        }
    }

    /// <summary>The key of a letter or a sign, by what it types; None for any other.</summary>
    internal static Key Named(char character) => char.ToLowerInvariant(character) switch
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

    internal static bool IsLetterOrSign(Key key) => key is >= Key.A and <= Key.Z or Key.OemSemicolon or Key.OemPlus
        or Key.OemComma or Key.OemMinus or Key.OemPeriod or Key.OemQuestion or Key.OemTilde or Key.OemOpenBrackets
        or Key.OemPipe or Key.OemCloseBrackets or Key.OemQuotes;

    /// <summary>The hardware codes of <paramref name="key"/>: where <paramref name="inLayout"/> has it, else by position.
    /// </summary>
    internal static IEnumerable<ushort> CodesOf(Key key, Dictionary<ushort, Key> inLayout)
    {
        foreach (var (code, entry) in Keys)
        {
            if ((inLayout.TryGetValue(code, out var named) ? named : entry.Key) == key)
                yield return code;
        }
    }

    private static readonly Dictionary<uint, ushort> CodesByUsage = Keys
        .GroupBy(entry => KeyboardPage | entry.Value.Usage)
        .ToDictionary(group => group.Key, group => group.Min(entry => entry.Key));

    /// <summary>The HID usage of the physical key at <paramref name="keyCode"/>, its page with it; 0 for one with none.
    /// </summary>
    internal static uint ToHidUsage(ushort keyCode) => Keys.TryGetValue(keyCode, out var key) ? KeyboardPage | key.Usage : 0;

    /// <summary>The Mac key code of the key at HID usage <paramref name="usage"/>; false for a usage no key code has.
    /// </summary>
    public static bool TryFromHidUsage(uint usage, out ushort keyCode) => CodesByUsage.TryGetValue(usage, out keyCode);
}
