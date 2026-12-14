using System;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Universes;

/// <summary>The input method of the panel a universe is shown in, as the universe asks: its windows at the caret of the
/// universe's focused text, and off while that text is a password - only while the panel holds the keyboard, so a field
/// of the window beside it keeps its own.</summary>
internal sealed class UniverseInputMethod : IDisposable
{
    private readonly IInputComponent _panel;
    private Rect _caret;
    private bool _enabled = true;
    private IRootVisualComponent _offIn;
    private bool _disposed;

    public UniverseInputMethod(IInputComponent panel)
    {
        _panel = panel;
        panel.GotKeyboardFocus += OnKeyboardFocusChanged;
        panel.LostKeyboardFocus += OnKeyboardFocusChanged;
        panel.DetachedFromVisualTreeEvent += OnDetachedFromVisualTree;
    }

    /// <summary>The caret of the universe's focused text, in the surface's pixels. From any thread.</summary>
    public void ShowCaret(Rectangle<float> caret, float pixelsPerPoint) => OnPanelsThread(() =>
    {
        _caret = new Rect(caret.X / pixelsPerPoint, caret.Y / pixelsPerPoint, caret.Width / pixelsPerPoint,
            caret.Height / pixelsPerPoint);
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
        if (!_disposed && _panel.IsKeyboardFocused && _caret.Height > 0)
        {
            InputMethod.SetCaretBounds(_panel, _caret);
        }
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
