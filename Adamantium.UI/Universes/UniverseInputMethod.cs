using System;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Universes;

/// <summary>The panel's input method as its universe asks - at the caret of its focused text, off for a password - only
/// while the panel holds the keyboard, so a field of the window beside it keeps its own.</summary>
internal sealed class UniverseInputMethod : IDisposable
{
    private readonly IInputComponent _panel;
    private readonly Func<float> _pixelsPerPoint;
    private Rectangle<float> _caret;
    private bool _enabled = true;
    private IRootVisualComponent _offIn;
    private bool _disposed;

    /// <summary><paramref name="pixelsPerPoint"/>: the surface's pixels per point of the panel, asked as the caret is put.
    /// </summary>
    public UniverseInputMethod(IInputComponent panel, Func<float> pixelsPerPoint)
    {
        _panel = panel;
        _pixelsPerPoint = pixelsPerPoint;
        panel.GotKeyboardFocus += OnKeyboardFocusChanged;
        panel.LostKeyboardFocus += OnKeyboardFocusChanged;
        panel.DetachedFromVisualTreeEvent += OnDetachedFromVisualTree;
    }

    /// <summary>The caret of the universe's focused text, in the surface's pixels. From any thread.</summary>
    public void ShowCaret(Rectangle<float> caret) => OnPanelsThread(() =>
    {
        _caret = caret;
        PutCaret();
    });

    /// <summary>Whether the universe lets the input method compose. From any thread.</summary>
    public void Enable(bool enabled) => OnPanelsThread(() =>
    {
        _enabled = enabled;
        Apply();
    });

    public void Dispose() => OnPanelsThread(() =>
    {
        _disposed = true;
        _panel.GotKeyboardFocus -= OnKeyboardFocusChanged;
        _panel.LostKeyboardFocus -= OnKeyboardFocusChanged;
        _panel.DetachedFromVisualTreeEvent -= OnDetachedFromVisualTree;
        TurnBackOn();
    });

    private void OnKeyboardFocusChanged(object sender, KeyboardFocusChangedEventArgs e)
    {
        Apply();
        PutCaret();
    }

    private void OnDetachedFromVisualTree(object sender, VisualTreeAttachmentEventArgs e) => TurnBackOn();

    private void PutCaret()
    {
        if (_disposed || !_panel.IsKeyboardFocused || _caret.Height <= 0)
        {
            return;
        }

        var scale = _pixelsPerPoint();
        InputMethod.SetCaretBounds(_panel,
            new Rect(_caret.X / scale, _caret.Y / scale, _caret.Width / scale, _caret.Height / scale));
    }

    // Off in the panel's root while the universe asks it and the panel holds the keyboard; back on otherwise.
    private void Apply()
    {
        if (_disposed || _enabled || !_panel.IsKeyboardFocused)
        {
            TurnBackOn();
            return;
        }

        if (_offIn == null && _panel.RootVisual is { } root)
        {
            _offIn = root;
            root.EnableInputMethod(false);
        }
    }

    private void TurnBackOn()
    {
        _offIn?.EnableInputMethod(true);
        _offIn = null;
    }

    private void OnPanelsThread(Action action)
    {
        if (_panel is IDispatcherComponent component)
        {
            component.RunOnUIThread(action);
        }
        else
        {
            action();
        }
    }
}
