using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Adamantium.Apple.Foundation;
using Adamantium.UI.Core.Input.Raw;

namespace Adamantium.UI.Platforms.Apple;

/// <summary>What the input method makes of the keys: what it composes, what it types, the keys it has no use for. It
/// is told of the text typed since the caret last moved, to replace in it a letter held down by its accent.</summary>
internal sealed class AppleTextInput(ITextInputTarget target)
{
    private readonly List<Action> _made = [];
    private string _typed = string.Empty;
    private string _composed = string.Empty;
    private NSRange _composedSelection;
    private bool _isComposing;
    private bool _inKey;
    private bool _wasTold;
    private bool _wasCommanded;
    private bool _replaced;

    /// <summary>The text told to the input method: what was typed, and what is being composed after it.</summary>
    internal string Text => _typed + _composed;

    /// <summary>Where what is composed stands in <see cref="Text"/>.</summary>
    internal NSRange MarkedRange => _composed.Length > 0 ? new NSRange(_typed.Length, _composed.Length) : NSRange.None;

    /// <summary>Where the caret is in <see cref="Text"/>.</summary>
    internal NSRange SelectedRange => _composed.Length > 0
        ? new NSRange(_typed.Length + _composedSelection.Location, _composedSelection.Length)
        : new NSRange(_typed.Length, 0);

    internal bool IsComposing => _isComposing;

    /// <summary>Which composition this is, the last one's when none is.</summary>
    internal int CompositionNumber { get; private set; }

    /// <summary>Whether whole words are written, which the input method corrects by those before: it is told of all of the
    /// line up to the caret, not of what was typed last only.</summary>
    internal bool IsProse { get; set; }

    /// <summary>Hands a key to the input method and reports what it made of it, with the key itself unless the input
    /// method took it for what is composed or for an accent. False when it has no use for the key at all.</summary>
    internal bool Press(Func<bool> interpret, Action reportKey)
    {
        var wasComposing = _isComposing;
        _inKey = true;
        _wasTold = false;
        _wasCommanded = false;
        _replaced = false;
        bool taken;
        try
        {
            taken = interpret();
        }
        finally
        {
            _inKey = false;
        }

        if (!wasComposing && (_wasTold ? !_replaced : _wasCommanded || !taken))
            reportKey();

        foreach (var report in _made)
            report();
        _made.Clear();

        // One that ended the composition as well as doing its own - an arrow after a dead key - does its own after it.
        if (wasComposing && (!taken || _wasCommanded && !_isComposing))
            reportKey();

        if (_wasCommanded)
            _typed = string.Empty;
        return taken;
    }

    /// <summary>The caret went elsewhere: what was typed is no longer before it.</summary>
    internal void ForgetTyped() => _typed = string.Empty;

    /// <summary>The line before the caret is <paramref name="line"/> now, whoever wrote it.</summary>
    internal void Recall(string line) => _typed = line;

    /// <summary>Backspace took the character before the caret, or the last of what is composed.</summary>
    internal void TakeBackLast()
    {
        if (_composed.Length > 0)
        {
            var left = WithoutLast(_composed);
            Compose(left, new NSRange(left.Length, 0), NSRange.None);
        }
        else
        {
            _typed = WithoutLast(_typed);
        }
    }

    /// <summary>Text typed; <paramref name="replaced"/>, in <see cref="Text"/>, is what it takes the place of, none for
    /// what is composed.</summary>
    internal void Insert(string text, NSRange replaced)
    {
        _wasTold = true;
        text = Printable(text) + Erase(replaced);
        if (text.Length > 0)
        {
            _typed = IsProse ? _typed + text : text;
            Report(() => target.Type(text));
        }

        EndComposing();
    }

    /// <summary>Text being composed, with what is selected of it.</summary>
    internal void Compose(string text, NSRange selected, NSRange replaced)
    {
        _wasTold = true;
        // Composed among what was typed, it would be shown at the caret: what stands after it goes before.
        if (Erase(replaced) is { Length: > 0 } after)
        {
            _typed += after;
            Report(() => target.Type(after));
        }

        if (string.IsNullOrEmpty(text))
        {
            EndComposing();
            return;
        }

        _composed = text;
        var start = (nint)Math.Clamp(selected.Location, 0, text.Length);
        _composedSelection = new NSRange(start, Math.Clamp(selected.Length, 0, text.Length - start));
        if (!_isComposing)
        {
            _isComposing = true;
            CompositionNumber++;
            Report(() => target.Compose(RawTextCompositionEventType.Started, string.Empty, 0));
        }

        var cursor = (int)_composedSelection.End;
        Report(() => target.Compose(RawTextCompositionEventType.Changed, text, cursor));
    }

    /// <summary>What is composed is typed as it is.</summary>
    internal void Commit()
    {
        if (_isComposing)
            Insert(_composed, NSRange.None);
    }

    /// <summary>What is composed is let go of.</summary>
    internal void Discard() => EndComposing();

    /// <summary>The input method has no use for the key but as a command.</summary>
    internal void Command() => _wasCommanded = true;

    /// <summary>A part of <see cref="Text"/>, and which; null where there is none.</summary>
    internal string Part(NSRange range, out NSRange actual)
    {
        var text = Text;
        actual = NSRange.None;
        if (!range.IsFound || range.Location < 0 || range.Location > text.Length)
            return null;

        actual = new NSRange(range.Location, Math.Clamp(range.Length, 0, text.Length - range.Location));
        return actual.Length > 0 ? text.Substring((int)actual.Location, (int)actual.Length) : null;
    }

    // What was typed is taken back to the caret, from where the range starts; the answer is what stands after the
    // range, to be typed again.
    private string Erase(NSRange replaced)
    {
        // While composing, the input method replaces what it composes.
        if (!replaced.IsFound || replaced.Length <= 0 || _composed.Length > 0 || replaced.Location < 0 ||
            replaced.Location >= _typed.Length)
            return string.Empty;

        var erased = _typed[(int)replaced.Location..];
        var after = replaced.End < _typed.Length ? _typed[(int)replaced.End..] : string.Empty;
        _typed = _typed[..(int)replaced.Location];
        _replaced = _inKey;
        Report(() => target.Erase(erased));
        return after;
    }

    // A character of several units, as an emoji, goes whole.
    private static string WithoutLast(string text)
    {
        var starts = StringInfo.ParseCombiningCharacters(text);
        return starts.Length > 0 ? text[..starts[^1]] : text;
    }

    // A key that types nothing may come as a character of AppKit's own.
    private static string Printable(string text) => string.IsNullOrEmpty(text)
        ? string.Empty
        : string.Concat(text.Where(character => !char.IsControl(character) && character is < '' or > ''));

    private void EndComposing()
    {
        _composed = string.Empty;
        if (!_isComposing)
            return;

        _isComposing = false;
        Report(() => target.Compose(RawTextCompositionEventType.Ended, string.Empty, 0));
    }

    private void Report(Action report)
    {
        if (_inKey)
            _made.Add(report);
        else
            report();
    }
}
