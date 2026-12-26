using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Carries a floating window under the finger or the mouse that holds it: what a desktop does by itself, UIKit
/// does not. As there, the pointer's moves then reach no element until it lets go.</summary>
internal sealed class IOSWindowCarrier
{
    // The pointers that are down, the mouse by its left button; the one that did something last is the last.
    private readonly List<uint> _down = [];
    private IOSWindowWorker _window;
    private uint _pointer;
    private Vector2<double> _grab;

    /// <summary>Has the pointer that moved last of those down carry <paramref name="window"/>, held
    /// <paramref name="grab"/> from its corner, in pixels. False when none is down.</summary>
    internal bool Carry(IOSWindowWorker window, Vector2<double> grab)
    {
        if (_down.Count == 0)
        {
            return false;
        }

        PutDown();
        (_window, _pointer, _grab) = (window, _down[^1], grab);
        return true;
    }

    internal bool IsCarrying(IOSWindowWorker window) => _window == window;

    /// <summary>Passes on to <paramref name="pointers"/> what a pointer at <paramref name="position"/> of the display did,
    /// but for the moves of the one that carries the window; that one's letting go puts the window down.</summary>
    internal void Pass(RawPointerEventArgs told, PixelPoint position, PointerDevice pointers)
    {
        var isCarrying = _window != null && _pointer == told.PointerId;
        if (told.EventType == RawPointerEventType.Move && isCarrying)
        {
            pointers.EndHold(told.PointerId, told.Timestamp);
            _window.MoveTo(position.X - _grab.X, position.Y - _grab.Y);
            return;
        }

        var letsGo = Note(told);
        pointers.ProcessEvent(told);
        if (letsGo && isCarrying)
        {
            PutDown();
        }
    }

    /// <summary>The window closes: nothing is carried on.</summary>
    internal void Forget(IOSWindowWorker window)
    {
        if (_window == window)
        {
            _window = null;
        }
    }

    // Whether the pointer let go of what it held.
    private bool Note(RawPointerEventArgs told)
    {
        var isOfHoldingButton = told.ChangedButton is not (MouseButtons.Right or MouseButtons.Middle);
        var letsGo = told.EventType == RawPointerEventType.Cancel ||
                     told.EventType == RawPointerEventType.Up && isOfHoldingButton;
        var wasDown = _down.Remove(told.PointerId);
        if (told.EventType == RawPointerEventType.Down && isOfHoldingButton || wasDown && !letsGo)
        {
            _down.Add(told.PointerId);
        }

        return letsGo;
    }

    private void PutDown()
    {
        var window = _window;
        _window = null;
        window?.EndMove();
    }
}
