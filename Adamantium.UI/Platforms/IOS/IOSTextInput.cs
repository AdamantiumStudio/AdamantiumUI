using System;
using System.Globalization;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.IOS.UIKit;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Platforms.Apple;
using Adamantium.UI.Text;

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

    // The box with the focus whose spelling is checked; null for any other entry.
    private TextBox _prose;

    // Told to the elements' thread of work, and not to the elements yet.
    private int _pending;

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

    /// <summary>Whether the keyboard suggests words and corrects them: where the spelling is checked anyway
    /// (<see cref="SpellCheck"/>), for any other entry may be for code or numbers.</summary>
    internal bool IsProse => _typed.IsProse;

    /// <summary>Whether what is typed is a secret, as a password.</summary>
    internal bool IsSecret { get; private set; }

    /// <summary>Whom UIKit wants told of changes the keyboard did not make; null for no one.</summary>
    internal IntPtr Delegate { get; set; }

    /// <summary>The text the keyboard knows of: typed since the caret was last put elsewhere - of prose, all of the line
    /// before it - and composed.</summary>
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
        FollowBox(null);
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

        // Over a menu of the entry the keyboard stays, but does not come: the user may have hidden it.
        var entry = FindEdited();
        var isEdited = TakesText || entry != null && _textView != IntPtr.Zero && UIResponder.IsFirst(_textView);
        var view = isEdited ? _textView : _keysView;
        var showedKeyboard = ShowsKeyboard;
        var wasProse = IsProse;
        FollowBox(isEdited && entry is TextBox box && SpellCheck.GetIsEnabled(box) ? box : null);
        ShowsKeyboard = TakesText ? showsKeyboard : isEdited && showedKeyboard;
        if (view == IntPtr.Zero)
        {
            return;
        }

        if (!UIResponder.IsFirst(view))
        {
            UIResponder.BecomeFirst(view);
        }
        else if (isEdited && (ShowsKeyboard != showedKeyboard || IsProse != wasProse))
        {
            UIResponder.ReloadInputViews(view);
        }
    }

    private void FollowBox(TextBox box)
    {
        if (!ReferenceEquals(_prose, box))
        {
            if (_prose != null)
            {
                _prose.PropertyChanged -= OnProseChanged;
            }

            _prose = box;
            _typed.IsProse = box != null;
            if (box != null)
            {
                box.PropertyChanged += OnProseChanged;
            }
        }

        RecallLine();
    }

    private void OnProseChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property == TextBoxBase.CaretIndexProperty || e.Property == TextBoxBase.SelectionLengthProperty ||
            e.Property == TextBox.TextProperty)
        {
            // An edit changes them one by one.
            _context.Dispatcher.Post(RecallLine);
        }
    }

    // The keyboard is told of the line as it is, however the caret came there, but not while it is ahead of the box.
    private void RecallLine()
    {
        if (_prose == null || _pending > 0 || _typed.IsComposing || _textView == IntPtr.Zero)
        {
            return;
        }

        var text = _prose.Text ?? string.Empty;
        var before = _prose.SelectionLength > 0 ? 0 : Math.Clamp(_prose.CaretIndex, 0, text.Length);
        var line = text.AsSpan(0, before);
        line = line[(line.LastIndexOfAny('\r', '\n') + 1)..];
        if (!line.SequenceEqual(Text))
        {
            var recalled = line.ToString();
            Change(() => _typed.Recall(recalled));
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
    internal Rect FindShown() => FindEdited() is IUIComponent entry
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
                if (!IsProse)
                {
                    _typed.ForgetTyped();
                }
            });
        }
    }

    /// <summary>A key was pressed that may do anything to what was typed. Of prose the line is known again once it has.
    /// </summary>
    internal void ForgetTyped()
    {
        if (Text.Length > 0 && !IsProse)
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
        if (!_hasKeys)
        {
            return;
        }

        DropTyped();
        if (e.NewFocus != null)
        {
            FollowFocus();
        }
        else
        {
            // A menu that closes lets go of it just to give it back.
            _context.Dispatcher.Post(FollowLostFocus);
        }
    }

    private void FollowLostFocus()
    {
        if (_hasKeys && _textView != IntPtr.Zero && _context.Focus.Focused == null)
        {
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

    // The entry with the focus, or the one whose menu has it.
    private ITextEntry FindEdited() =>
        _context.Focus.FindEditedEntry() is { } entry &&
        ReferenceEquals((entry as IUIComponent)?.RootVisual?.Window, _window) ? entry : null;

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

    private void Report(Action report)
    {
        _pending++;
        _context.Dispatcher.Post(() =>
        {
            _pending--;
            if (!_window.IsClosed)
            {
                report();
                CaretMoved?.Invoke();
                RecallLine();
            }
        });
    }
}
