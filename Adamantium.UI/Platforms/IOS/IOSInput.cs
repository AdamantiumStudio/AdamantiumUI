using System.Collections.Generic;
using Adamantium.Apple.Foundation;
using Adamantium.IOS.UIKit;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Where the last touch was and which keys are held, by what UIKit told last: it is not asked.</summary>
internal sealed class IOSInput : INativeMouse, INativeKeyboard, INativePlatformSettings
{
    private const uint UsualDoubleClickTime = 500;
    private const uint UsualKeyRepeatDelay = 400;
    private const uint UsualKeyRepeatInterval = 33;

    /// <summary>How far UIKit lets a finger stray before a tap becomes a drag, in points.</summary>
    internal const double DragDistance = 10;

    // How far apart the two taps of a finger may land, in points.
    private const double DoubleTapDistance = 40;

    private readonly Dictionary<uint, Key> _held = [];
    private uint _lastTouch = PointerDevice.MouseId;
    private bool _isCapsLocked;
    private double _scale = 1;

    public PixelPoint Position { get; set; }

    public bool HasRightToLeftLayout => false;

    public uint DoubleClickTime => UsualDoubleClickTime;

    public Size<double> DoubleClickSize => new(DoubleTapDistance, DoubleTapDistance);

    public uint HoverTime => 0;

    public Size<double> DragThreshold => new(DragDistance * _scale, DragDistance * _scale);

    public uint KeyRepeatDelay => UsualKeyRepeatDelay;

    public uint KeyRepeatInterval => UsualKeyRepeatInterval;

    public IReadOnlyList<string> UserLanguages { get; } = NSLocale.PreferredLanguages;

    /// <summary>The modifiers UIKit told of last.</summary>
    internal InputModifiers Modifiers { get; private set; }

    /// <summary>The pointer id of a finger or a pencil put down, no other's in any window.</summary>
    internal uint NumberTouch() => ++_lastTouch;

    public bool IsKeyDown(Key key) => key switch
    {
        Key.Ctrl => IsHeld(Key.LeftCtrl) || IsHeld(Key.RightCtrl),
        Key.Shift => IsHeld(Key.LeftShift) || IsHeld(Key.RightShift),
        Key.Alt => IsHeld(Key.LeftAlt) || IsHeld(Key.RightAlt),
        _ => IsHeld(key)
    };

    public bool IsKeyToggled(Key key) => key == Key.CapsLock && _isCapsLocked;

    /// <summary>Notes the key at a place, by its HID usage, going down; gives which it is.</summary>
    public Key Press(uint usage, string typed) => _held[usage] = IOSKeys.KeyOf(usage, typed);

    /// <summary>Notes a key coming up; gives the one it was pressed as, though the layout has changed since. False for
    /// one not known to be held.</summary>
    public bool TryRelease(uint usage, out Key released) => _held.Remove(usage, out released);

    /// <summary>Forgets the keys held: the application no longer hears of them.</summary>
    public void ReleaseAll() => _held.Clear();

    /// <summary>The modifiers of a key: UIKit's own, on the side pressed.</summary>
    public InputModifiers Read(UIKeyModifierFlags flags)
    {
        _isCapsLocked = flags.HasFlag(UIKeyModifierFlags.CapsLock);
        Modifiers = Read(flags.HasFlag(UIKeyModifierFlags.Shift), Key.RightShift, InputModifiers.LeftShift,
                        InputModifiers.RightShift) |
                    Read(flags.HasFlag(UIKeyModifierFlags.Command), Key.RightCtrl, InputModifiers.LeftControl,
                        InputModifiers.RightControl) |
                    Read(flags.HasFlag(UIKeyModifierFlags.Option), Key.RightAlt, InputModifiers.LeftAlt,
                        InputModifiers.RightAlt) |
                    Read(flags.HasFlag(UIKeyModifierFlags.Control), Key.RightWin, InputModifiers.LeftWindows,
                        InputModifiers.RightWindows);
        return Modifiers;
    }

    public void MoveTo(PixelPoint position, double scale)
    {
        Position = position;
        _scale = scale;
    }

    private InputModifiers Read(bool isHeld, Key right, InputModifiers onLeft, InputModifiers onRight) =>
        !isHeld ? InputModifiers.None : IsHeld(right) ? onRight : onLeft;

    private bool IsHeld(Key key) => _held.ContainsValue(key);
}
