using Adamantium.IOS.UIKit;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Platforms.MacOS;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The keys UIKit names, by their HID usage, as ours: the roles of Command and Control are those of a Mac.
/// </summary>
internal static class IOSKeys
{
    private const uint KeyboardPage = 0x0007_0000;
    private const uint Space = 0x2C;
    private const uint CapsLock = 0x39;
    private const uint Globe = 0x29D;
    private const uint FirstModifier = 0xE0;
    private const uint LastModifier = 0xE7;

    /// <summary>The place of a key as <see cref="KeyPressInfo.PhysicalKey"/> has it.</summary>
    internal static uint PlaceOf(uint usage) => KeyboardPage | usage;

    /// <summary>The key pressed: a letter or a sign where the layout has it, any other by its place. A layout of no
    /// Latin letters has them by place, so the shortcuts stay.</summary>
    internal static Key KeyOf(uint usage, string typed)
    {
        var place = MacOSKeys.TryFromHidUsage(PlaceOf(usage), out var code) ? MacOSKeys.ToKey(code) : Key.None;
        return typed.Length == 1 && MacOSKeys.IsLetterOrSign(place) &&
               MacOSKeys.Named(typed[0]) is var named and not Key.None
            ? named
            : place;
    }

    /// <summary>Whether the key is only held along with others.</summary>
    internal static bool IsModifier(uint usage) => usage is CapsLock or >= FirstModifier and <= LastModifier;

    /// <summary>Whether the system switches the language by it: Globe, or Space with Control.</summary>
    internal static bool SwitchesLanguage(uint usage, UIKeyModifierFlags held) => usage == Globe ||
        usage == Space && held.HasFlag(UIKeyModifierFlags.Control) && !held.HasFlag(UIKeyModifierFlags.Command);

    /// <summary>Whether the key types a character, or begins one as a dead key does: letters, digits, signs and Space,
    /// on the number pad and on keyboards of other countries too.</summary>
    internal static bool Types(uint usage) =>
        usage is >= 0x04 and <= 0x27 or >= 0x2C and <= 0x38 or >= 0x54 and <= 0x57 or >= 0x59 and <= 0x64 or 0x67
            or >= 0x85 and <= 0x98;
}
