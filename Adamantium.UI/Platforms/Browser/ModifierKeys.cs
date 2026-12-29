using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>The two keys of a modifier and what an event says of each.</summary>
internal sealed record ModifierKeys(Key Left, Key Right, InputModifiers OnLeft, InputModifiers OnRight)
{
    public static readonly ModifierKeys Shift =
        new(Key.LeftShift, Key.RightShift, InputModifiers.LeftShift, InputModifiers.RightShift);

    public static readonly ModifierKeys Control =
        new(Key.LeftCtrl, Key.RightCtrl, InputModifiers.LeftControl, InputModifiers.RightControl);

    public static readonly ModifierKeys Alt =
        new(Key.LeftAlt, Key.RightAlt, InputModifiers.LeftAlt, InputModifiers.RightAlt);

    public static readonly ModifierKeys Windows =
        new(Key.LeftWin, Key.RightWin, InputModifiers.LeftWindows, InputModifiers.RightWindows);
}
