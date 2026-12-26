using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>Where the mouse is and which keys are held, by what the page told last: a browser is not asked.</summary>
[SupportedOSPlatform("browser")]
internal sealed class BrowserInput : INativeMouse, INativeKeyboard, INativePlatformSettings
{
    private const uint UsualDoubleClickTime = 500;
    private const uint UsualKeyRepeatDelay = 500;
    private const uint UsualKeyRepeatInterval = 33;
    private const double DragDistance = 4;

    private readonly Dictionary<string, Key> _held = [];
    private PixelPoint _position;
    private bool _isApple;
    private bool _isCapsLocked;
    private bool _isNumLocked;
    private double _scale = 1;

    public PixelPoint Position
    {
        get => _position;
        set { }
    }

    public bool HasRightToLeftLayout => false;

    public uint DoubleClickTime => UsualDoubleClickTime;

    public Size<double> DoubleClickSize => default;

    public uint HoverTime => 0;

    public Size<double> DragThreshold => new(DragDistance * _scale, DragDistance * _scale);

    public uint KeyRepeatDelay => UsualKeyRepeatDelay;

    public uint KeyRepeatInterval => UsualKeyRepeatInterval;

    public IReadOnlyList<string> UserLanguages { get; private set; } = [];

    public bool IsBusy { get; set; }

    /// <summary>The mouse buttons held, by what any window was told last.</summary>
    public MouseButtons Held { get; set; }

    /// <summary>The floating window the mouse carries; null while it carries none.</summary>
    public CarriedWindow Carried { get; set; }

    /// <summary>Asks the page what does not change while it is open.</summary>
    public void Open()
    {
        _isApple = BrowserPage.IsOnApple();
        UserLanguages = BrowserPage.GetLanguages();
    }

    public void MoveMouse(PixelPoint position, double scale)
    {
        _position = position;
        _scale = scale;
    }

    public bool IsKeyDown(Key key) => key switch
    {
        Key.Ctrl => IsHeld(Key.LeftCtrl) || IsHeld(Key.RightCtrl),
        Key.Shift => IsHeld(Key.LeftShift) || IsHeld(Key.RightShift),
        Key.Alt => IsHeld(Key.LeftAlt) || IsHeld(Key.RightAlt),
        _ => IsHeld(key)
    };

    public bool IsKeyToggled(Key key) => key switch
    {
        Key.CapsLock => _isCapsLocked,
        Key.NumLock => _isNumLocked,
        _ => false
    };

    /// <summary>Notes a key going down; gives which it is.</summary>
    public Key Press(string code, string key) => _held[PlaceOf(code, key)] = KeyOf(code, key);

    /// <summary>Notes a key coming up; gives the one it was pressed as, though the layout has changed since.</summary>
    public Key Release(string code, string key)
    {
        var released = _held.Remove(PlaceOf(code, key), out var pressed) ? pressed : KeyOf(code, key);
        if (_isApple && released is Key.LeftCtrl or Key.RightCtrl)
        {
            // A Mac tells of no key let go of while Command is held.
            ReleaseAll();
        }

        return released;
    }

    /// <summary>Forgets the keys held: the page no longer hears of them.</summary>
    public void ReleaseAll() => _held.Clear();

    /// <summary>The modifiers of an event: its own, on the side its key was pressed on.</summary>
    public InputModifiers Read(PageModifiers modifiers)
    {
        _isCapsLocked = modifiers.HasFlag(PageModifiers.CapsLock);
        _isNumLocked = modifiers.HasFlag(PageModifiers.NumLock);
        var shift = Read(ModifierKeys.Shift, modifiers.HasFlag(PageModifiers.Shift));
        if (modifiers.HasFlag(PageModifiers.AltGraph) && !_isApple)
        {
            // Windows holds Control along with it, which is no shortcut's; on a Mac some tell of Option so.
            return InputModifiers.RightAlt | shift;
        }

        var (control, windows) = _isApple
            ? (PageModifiers.Meta, PageModifiers.Control)
            : (PageModifiers.Control, PageModifiers.Meta);
        return shift | Read(ModifierKeys.Control, modifiers.HasFlag(control)) |
               Read(ModifierKeys.Alt, modifiers.HasFlag(PageModifiers.Alt)) |
               Read(ModifierKeys.Windows, modifiers.HasFlag(windows));
    }

    private InputModifiers Read(ModifierKeys keys, bool isHeld)
    {
        // A press or a release may pass untold: outside the window, or while an input method has the keyboard.
        if (!isHeld)
        {
            foreach (var (place, key) in _held)
            {
                if (key == keys.Left || key == keys.Right)
                {
                    _held.Remove(place);
                }
            }

            return InputModifiers.None;
        }

        if (!IsHeld(keys.Left) && !IsHeld(keys.Right))
        {
            _held[keys.Left.ToString()] = keys.Left;
        }

        return IsHeld(keys.Right) ? keys.OnRight : keys.OnLeft;
    }

    private bool IsHeld(Key key) => _held.ContainsValue(key);

    private static string PlaceOf(string code, string key) => code.Length > 0 ? code : key;

    private Key KeyOf(string code, string key)
    {
        var pressed = BrowserKeys.KeyOf(code, key);
        if (!_isApple)
        {
            return pressed;
        }

        // Command is Control's role, as in the Mac's own applications.
        return pressed switch
        {
            Key.LeftWin => Key.LeftCtrl,
            Key.RightWin => Key.RightCtrl,
            Key.LeftCtrl => Key.LeftWin,
            Key.RightCtrl => Key.RightWin,
            _ => pressed
        };
    }
}
