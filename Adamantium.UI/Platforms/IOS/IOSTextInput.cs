using System;
using System.Globalization;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.IOS.UIKit;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Platforms.Apple;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>What the keyboard on the display and the input methods type into one window: the keyboard is shown while a
/// text entry has the focus. Main thread.</summary>
internal sealed class IOSTextInput : ITextInputTarget
{
    private readonly IWindow _window;
    private readonly IUIContext _context;
    private readonly AppleTextInput _typed;
    private IntPtr _textView;
    private IntPtr _keysView;
    private NSRange _selected = NSRange.None;
    private Vector2<double> _wentDownAt;
    private bool _isTouched;
    private bool _hasKeys;

    internal IOSTextInput(IWindow window, IUIContext context)
    {
        _window = window;
        _context = context;
        _typed = new AppleTextInput(this);
        context.Focus.Moved += OnFocusMoved;
    }

    /// <summary>The caret was put elsewhere: by typing, by a tap or with the focus.</summary>
    internal event Action CaretMoved;

    internal bool TakesText { get; private set; }

    /// <summary>Whether an entry with the focus brings the keyboard on the display up: not until the user first touches
    /// the window, as a window that opens has the focus in its first field. Attached keys type from the start.</summary>
    internal bool ShowsKeyboard { get; private set; }

    internal bool IsComposing => _typed.IsComposing;

    /// <summary>Whether what is typed is a secret, as a password.</summary>
    internal bool IsSecret { get; private set; }

    /// <summary>Whom UIKit wants told of changes the keyboard did not make; null for no one.</summary>
    internal IntPtr Delegate { get; set; }

    /// <summary>The text the keyboard knows of: typed since the caret was last put elsewhere, and composed.</summary>
    internal string Text => _typed.Text;

    internal NSRange MarkedRange => _typed.MarkedRange;

    /// <summary>What the keyboard types in place of, or the caret.</summary>
    internal NSRange SelectedRange => _selected.IsFound ? _selected : _typed.SelectedRange;

    /// <summary>Where the caret is on the view.</summary>
    internal CGRect Caret
    {
        get
        {
            var caret = _window.InputMethodCaret;
            return caret.IsEmpty ? default : new CGRect(caret.X, caret.Y, caret.Width, caret.Height);
        }
    }

    /// <summary>The keys go to <paramref name="textView"/> while text is typed, else to <paramref name="keysView"/>,
    /// which shows no keyboard.</summary>
    internal void Attach(IntPtr textView, IntPtr keysView)
    {
        _textView = textView;
        _keysView = keysView;
    }

    internal void Detach()
    {
        _context.Focus.Moved -= OnFocusMoved;
        _textView = IntPtr.Zero;
        _keysView = IntPtr.Zero;
    }

    /// <summary>Has the keys go where the focus is, and shows the keyboard or hides it.</summary>
    internal void FollowFocus() => Follow(_isTouched);

    /// <summary>The window has the keys, and its focus back: they go there, with the keyboard as it was left.</summary>
    internal void TakeKeys()
    {
        _hasKeys = true;
        DropTyped();
        Follow(ShowsKeyboard);
    }

    /// <summary>The window has the keys no longer, and is about to let its focus go.</summary>
    internal void LeaveKeys() => _hasKeys = false;

    /// <summary>The window takes no input for a while, though UIKit may still give it the keys: nothing is typed until
    /// <see cref="TakeKeys"/>, which brings the keyboard back as it was left.</summary>
    internal void StopTyping()
    {
        LeaveKeys();
        if (_textView != IntPtr.Zero && UIResponder.IsFirst(_textView))
        {
            UIResponder.BecomeFirst(_keysView);
        }
    }

    private void Follow(bool showsKeyboard)
    {
        CaretMoved?.Invoke();
        TakesText = FindEntry() != null;
        var view = TakesText ? _textView : _keysView;
        var showedKeyboard = ShowsKeyboard;
        ShowsKeyboard = TakesText && showsKeyboard;
        if (view == IntPtr.Zero)
        {
            return;
        }

        if (!UIResponder.IsFirst(view))
        {
            UIResponder.BecomeFirst(view);
        }
        else if (TakesText && ShowsKeyboard != showedKeyboard)
        {
            UIResponder.ReloadInputViews(view);
        }
    }

    /// <summary>Told what the elements were told of a pointer: a tap on the entry that has the focus already shows the
    /// keyboard, which the user may have hidden.</summary>
    internal void FollowPointer(RawPointerEventArgs told)
    {
        if (told.EventType == RawPointerEventType.Down)
        {
            _wentDownAt = told.Position;
            _isTouched = true;
        }
        else if (told.EventType == RawPointerEventType.Up &&
                 (told.Position - _wentDownAt).Length() < IOSInput.DragDistance &&
                 FindEntry() is IUIComponent entry && entry.TransformBoundsToVisual(_window).Contains(told.Position))
        {
            FollowFocus();
        }
    }

    /// <summary>What the user is to see as they type: the entry, or a tall one's caret; empty for none.</summary>
    internal Rect FindShown() => FindEntry() is IUIComponent entry
        ? EntryAboveKeyboard.FindShown(entry.TransformBoundsToVisual(_window), _window.InputMethodCaret)
        : Rect.Empty;

    internal void SetSecret(bool isSecret)
    {
        IsSecret = isSecret;
        if (_textView != IntPtr.Zero && UIResponder.IsFirst(_textView))
        {
            UIResponder.ReloadInputViews(_textView);
        }
    }

    /// <summary>The caret is about to go elsewhere: what is composed is typed as it is.</summary>
    internal void Leave()
    {
        if (_typed.IsComposing || Text.Length > 0)
        {
            Change(() =>
            {
                _typed.Commit();
                _typed.ForgetTyped();
            });
        }
    }

    internal void ForgetTyped()
    {
        if (Text.Length > 0)
        {
            Change(_typed.ForgetTyped);
        }
    }

    internal void Insert(string text)
    {
        var lines = text.Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            if (index > 0)
            {
                _typed.Commit();
                Press(Key.Enter);
                _typed.ForgetTyped();
            }

            if (lines[index] == "\t")
            {
                Press(Key.Tab);
            }
            else if (lines[index].Length > 0)
            {
                _typed.Insert(lines[index], TakeSelected());
            }
        }
    }

    internal void Replace(NSRange range, string text)
    {
        _selected = NSRange.None;
        _typed.Insert(text, range);
    }

    internal void Compose(string text, NSRange selected) => _typed.Compose(text, selected, TakeSelected());

    internal void Commit() => _typed.Commit();

    internal void Erase()
    {
        var selected = TakeSelected();
        if (selected.IsFound)
        {
            _typed.Insert(string.Empty, selected);
            return;
        }

        var wasComposing = _typed.IsComposing;
        _typed.TakeBackLast();
        if (!wasComposing)
        {
            Press(Key.BackSpace);
        }
    }

    /// <summary>The keyboard means to replace <paramref name="range"/>; an empty one is the caret's place.</summary>
    internal void Select(NSRange range) => _selected = range.Length > 0 ? range : NSRange.None;

    internal string Part(NSRange range) => _typed.Part(range, out _) ?? string.Empty;

    void ITextInputTarget.Type(string text) => Report(() => _context.Keyboard.ProcessEvent(
        new RawTextInputEventArgs(text, InputModifiers.None, Now), _window));

    void ITextInputTarget.Compose(RawTextCompositionEventType type, string text, int cursor)
    {
        if (!IsSecret)
        {
            Report(() => _context.Keyboard.ProcessEvent(
                new RawTextCompositionEventArgs(type, text, cursor, InputModifiers.None, Now), _window));
        }
    }

    void ITextInputTarget.Erase(string text) => Report(() =>
    {
        if (FindEntry()?.IsBeforeCaret(text) != true)
        {
            return;
        }

        for (var count = new StringInfo(text).LengthInTextElements; count > 0; count--)
        {
            PressNow(Key.BackSpace);
        }
    });

    private static uint Now => unchecked((uint)Environment.TickCount64);

    private void OnFocusMoved(object sender, FocusMovedEventArgs e)
    {
        // Without the keys the focus is followed as they are taken.
        if (_hasKeys)
        {
            DropTyped();
            FollowFocus();
        }
    }

    // What was typed, and what is composed still, was for where the focus was.
    private void DropTyped()
    {
        if (_typed.IsComposing || Text.Length > 0)
        {
            Change(() =>
            {
                _typed.Discard();
                _typed.ForgetTyped();
            });
        }
    }

    private ITextEntry FindEntry()
    {
        var focused = _context.Focus.Focused as IUIComponent;
        return ReferenceEquals(focused?.RootVisual?.Window, _window) ? CommandManager.EntryAround(focused) : null;
    }

    private NSRange TakeSelected()
    {
        var selected = _selected;
        _selected = NSRange.None;
        return selected;
    }

    private void Change(Action change)
    {
        UITextInput.TellChanging(Delegate, _textView);
        _selected = NSRange.None;
        change();
        UITextInput.TellChanged(Delegate, _textView);
    }

    private void Press(Key key) => Report(() => PressNow(key));

    private void PressNow(Key key)
    {
        var press = new KeyPressInfo { RepeatCount = 1 };
        _context.Keyboard.ProcessEvent(
            new RawKeyboardEventArgs(key, RawKeyboardEventType.KeyDown, press, InputModifiers.None, Now), _window);
        _context.Keyboard.ProcessEvent(
            new RawKeyboardEventArgs(key, RawKeyboardEventType.KeyUp, press, InputModifiers.None, Now), _window);
    }

    private void Report(Action report) => _context.Dispatcher.Post(() =>
    {
        if (!_window.IsClosed)
        {
            report();
            CaretMoved?.Invoke();
        }
    });
}
