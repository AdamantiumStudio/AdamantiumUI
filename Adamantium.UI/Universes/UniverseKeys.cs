using System;
using System.Collections.Generic;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Core.Input;
using UniverseModifierKeys = Adamantium.Multiverse.Input.ModifierKeys;

namespace Adamantium.UI.Universes;

/// <summary>The keys of the UI and the keys of a universe's input (USB HID usages) one for the other: a key pressed in the
/// panel a universe is shown in goes to it as its own, and a key the universe's input carries goes to the scene's controls
/// as the UI's.</summary>
internal static class UniverseKeys
{
    private static readonly HashSet<Keys> KnownKeys = [.. Enum.GetValues<Keys>()];

    /// <summary>The UI's keys as the universe's.</summary>
    internal static readonly IReadOnlyDictionary<Key, Keys> Translations = Build();

    // The universe's keys as the UI's: the first of the UI's keys that is one.
    private static readonly Dictionary<Keys, Key> Back = BuildBack();

    /// <summary>The universe's key for <paramref name="key"/> pressed at <paramref name="physicalKey"/>: the place on the
    /// keyboard when the platform says it, else the key.</summary>
    internal static bool TryTranslate(Key key, uint physicalKey, out Keys result)
    {
        if (physicalKey != 0 && KnownKeys.Contains((Keys)physicalKey))
        {
            result = (Keys)physicalKey;
            return true;
        }

        return Translations.TryGetValue(key, out result);
    }

    /// <summary>The UI's key for the universe's <paramref name="key"/>; its place on the keyboard is the key itself.</summary>
    internal static bool TryTranslate(Keys key, out Key result) => Back.TryGetValue(key, out result);

    /// <summary>The UI's modifiers as the universe's: either side's key for each.</summary>
    internal static UniverseModifierKeys ModifierKeysOf(InputModifiers modifiers)
    {
        var keys = UniverseModifierKeys.None;
        if ((modifiers & (InputModifiers.LeftAlt | InputModifiers.RightAlt)) != 0)
        {
            keys |= UniverseModifierKeys.Alt;
        }

        if ((modifiers & (InputModifiers.LeftControl | InputModifiers.RightControl)) != 0)
        {
            keys |= UniverseModifierKeys.Control;
        }

        if ((modifiers & (InputModifiers.LeftShift | InputModifiers.RightShift)) != 0)
        {
            keys |= UniverseModifierKeys.Shift;
        }

        if ((modifiers & (InputModifiers.LeftWindows | InputModifiers.RightWindows)) != 0)
        {
            keys |= UniverseModifierKeys.Meta;
        }

        return keys;
    }

    /// <summary>The universe's modifiers as the UI's, the left key of each: as <see cref="ModifierKeysOf"/> took them -
    /// Control is Command on a Mac.</summary>
    internal static InputModifiers ModifiersOf(UniverseModifierKeys keys)
    {
        var modifiers = InputModifiers.None;
        if ((keys & UniverseModifierKeys.Alt) != 0)
        {
            modifiers |= InputModifiers.LeftAlt;
        }

        if ((keys & UniverseModifierKeys.Control) != 0)
        {
            modifiers |= InputModifiers.LeftControl;
        }

        if ((keys & UniverseModifierKeys.Shift) != 0)
        {
            modifiers |= InputModifiers.LeftShift;
        }

        if ((keys & UniverseModifierKeys.Meta) != 0)
        {
            modifiers |= InputModifiers.LeftWindows;
        }

        return modifiers;
    }

    private static Dictionary<Key, Keys> Build()
    {
        var map = new Dictionary<Key, Keys>();
        map[Key.None] = Keys.None;
        map[Key.BackSpace] = Keys.Back;
        map[Key.Tab] = Keys.Tab;
        map[Key.Enter] = Keys.Enter;
        map[Key.Pause] = Keys.Pause;
        map[Key.CapsLock] = Keys.CapsLock;
        map[Key.IMEKana] = Keys.Kana;
        map[Key.IMEKanji] = Keys.Kanji;
        map[Key.Escape] = Keys.Escape;
        map[Key.IMEConvert] = Keys.ImeConvert;
        map[Key.IMENonconvert] = Keys.ImeNonConvert;
        map[Key.Space] = Keys.Space;
        map[Key.PageUp] = Keys.PageUp;
        map[Key.PageDown] = Keys.PageDown;
        map[Key.End] = Keys.End;
        map[Key.Home] = Keys.Home;
        map[Key.LeftArrow] = Keys.LeftArrow;
        map[Key.UpArrow] = Keys.UpArrow;
        map[Key.RightArrow] = Keys.RightArrow;
        map[Key.DownArrow] = Keys.DownArrow;
        map[Key.Select] = Keys.Select;
        map[Key.Execute] = Keys.Execute;
        map[Key.PrintScreen] = Keys.PrintScreen;
        map[Key.Insert] = Keys.Insert;
        map[Key.Delete] = Keys.Delete;
        map[Key.Help] = Keys.Help;
        map[Key.D0] = Keys.Digit0;
        map[Key.D1] = Keys.Digit1;
        map[Key.D2] = Keys.Digit2;
        map[Key.D3] = Keys.Digit3;
        map[Key.D4] = Keys.Digit4;
        map[Key.D5] = Keys.Digit5;
        map[Key.D6] = Keys.Digit6;
        map[Key.D7] = Keys.Digit7;
        map[Key.D8] = Keys.Digit8;
        map[Key.D9] = Keys.Digit9;
        map[Key.A] = Keys.A;
        map[Key.B] = Keys.B;
        map[Key.C] = Keys.C;
        map[Key.D] = Keys.D;
        map[Key.E] = Keys.E;
        map[Key.F] = Keys.F;
        map[Key.G] = Keys.G;
        map[Key.H] = Keys.H;
        map[Key.I] = Keys.I;
        map[Key.J] = Keys.J;
        map[Key.K] = Keys.K;
        map[Key.L] = Keys.L;
        map[Key.M] = Keys.M;
        map[Key.N] = Keys.N;
        map[Key.O] = Keys.O;
        map[Key.P] = Keys.P;
        map[Key.Q] = Keys.Q;
        map[Key.R] = Keys.R;
        map[Key.S] = Keys.S;
        map[Key.T] = Keys.T;
        map[Key.U] = Keys.U;
        map[Key.V] = Keys.V;
        map[Key.W] = Keys.W;
        map[Key.X] = Keys.X;
        map[Key.Y] = Keys.Y;
        map[Key.Z] = Keys.Z;
        map[Key.LeftWin] = Keys.LeftWindows;
        map[Key.RightWin] = Keys.RightWindows;
        map[Key.Apps] = Keys.Apps;
        map[Key.Sleep] = Keys.Sleep;
        map[Key.NumPad0] = Keys.NumPad0;
        map[Key.NumPad1] = Keys.NumPad1;
        map[Key.NumPad2] = Keys.NumPad2;
        map[Key.NumPad3] = Keys.NumPad3;
        map[Key.NumPad4] = Keys.NumPad4;
        map[Key.NumPad5] = Keys.NumPad5;
        map[Key.NumPad6] = Keys.NumPad6;
        map[Key.NumPad7] = Keys.NumPad7;
        map[Key.NumPad8] = Keys.NumPad8;
        map[Key.NumPad9] = Keys.NumPad9;
        map[Key.NumPadMultiply] = Keys.Multiply;
        map[Key.NumPadAdd] = Keys.Add;
        map[Key.Separator] = Keys.Separator;
        map[Key.NumPadSubtract] = Keys.Subtract;
        map[Key.NumPadDecimal] = Keys.Decimal;
        map[Key.NumPadDivide] = Keys.Divide;
        map[Key.F1] = Keys.F1;
        map[Key.F2] = Keys.F2;
        map[Key.F3] = Keys.F3;
        map[Key.F4] = Keys.F4;
        map[Key.F5] = Keys.F5;
        map[Key.F6] = Keys.F6;
        map[Key.F7] = Keys.F7;
        map[Key.F8] = Keys.F8;
        map[Key.F9] = Keys.F9;
        map[Key.F10] = Keys.F10;
        map[Key.F11] = Keys.F11;
        map[Key.F12] = Keys.F12;
        map[Key.F13] = Keys.F13;
        map[Key.F14] = Keys.F14;
        map[Key.F15] = Keys.F15;
        map[Key.F16] = Keys.F16;
        map[Key.F17] = Keys.F17;
        map[Key.F18] = Keys.F18;
        map[Key.F19] = Keys.F19;
        map[Key.F20] = Keys.F20;
        map[Key.F21] = Keys.F21;
        map[Key.F22] = Keys.F22;
        map[Key.F23] = Keys.F23;
        map[Key.F24] = Keys.F24;
        map[Key.NumLock] = Keys.NumLock;
        map[Key.ScrollLock] = Keys.ScrollLock;
        map[Key.LeftShift] = Keys.LeftShift;
        map[Key.RightShift] = Keys.RightShift;
        map[Key.LeftCtrl] = Keys.LeftControl;
        map[Key.RightCtrl] = Keys.RightControl;
        map[Key.LeftAlt] = Keys.LeftAlt;
        map[Key.RightAlt] = Keys.RightAlt;
        map[Key.BrowserBackward] = Keys.BrowserBack;
        map[Key.BrowserForward] = Keys.BrowserForward;
        map[Key.BrowserRefresh] = Keys.BrowserRefresh;
        map[Key.BrowserStop] = Keys.BrowserStop;
        map[Key.BrowserSearch] = Keys.BrowserSearch;
        map[Key.BrowserFavorites] = Keys.BrowserFavorites;
        map[Key.BrowserHome] = Keys.BrowserHome;
        map[Key.VolumeMute] = Keys.VolumeMute;
        map[Key.VolumeDown] = Keys.VolumeDown;
        map[Key.VolumeUp] = Keys.VolumeUp;
        map[Key.NextTrack] = Keys.MediaNextTrack;
        map[Key.PrevTrack] = Keys.MediaPreviousTrack;
        map[Key.StopMedia] = Keys.MediaStop;
        map[Key.PlayPauseMedia] = Keys.MediaPlayPause;
        map[Key.LaunchMail] = Keys.LaunchMail;
        map[Key.LaunchMediaSelect] = Keys.SelectMedia;
        map[Key.LaunchApp1] = Keys.LaunchApplication1;
        map[Key.LaunchApp2] = Keys.LaunchApplication2;
        map[Key.OemSemicolon] = Keys.OemSemicolon;
        map[Key.OemPlus] = Keys.OemPlus;
        map[Key.OemComma] = Keys.OemComma;
        map[Key.OemMinus] = Keys.OemMinus;
        map[Key.OemPeriod] = Keys.OemPeriod;
        map[Key.OemQuestion] = Keys.OemQuestion;
        map[Key.OemTilde] = Keys.OemTilde;
        map[Key.OemOpenBrackets] = Keys.OemOpenBrackets;
        map[Key.OemPipe] = Keys.OemPipe;
        map[Key.OemCloseBrackets] = Keys.OemCloseBrackets;
        map[Key.OemQuotes] = Keys.OemQuotes;
        map[Key.OemBackSlash] = Keys.OemBackslash;
        map[Key.CrSel] = Keys.Crsel;
        map[Key.ExSel] = Keys.Exsel;
        map[Key.OemClear] = Keys.OemClear;
        map[Key.Shift] = Keys.Shift;
        map[Key.Ctrl] = Keys.Control;
        map[Key.Alt] = Keys.Alt;
        return map;
    }

    private static Dictionary<Keys, Key> BuildBack()
    {
        var back = new Dictionary<Keys, Key>();
        foreach (var (key, keys) in Translations)
        {
            back.TryAdd(keys, key);
        }

        return back;
    }
}
