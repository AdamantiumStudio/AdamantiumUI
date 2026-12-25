using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.IOS.UIKit;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The pointer of a mouse or a trackpad over one window: UIKit tells of it as a hover while no button is held,
/// as a touch while one is. Main thread.</summary>
internal sealed class IOSPointer(IWindow window, IUIContext context, IOSInput input, IOSTextInput text)
{
    private InputModifiers _held;

    /// <summary>Whether a button is held.</summary>
    internal bool IsDown => _held != InputModifiers.None;

    /// <summary>A step of a hover (<see cref="UIHoverGestureRecognizer"/>).</summary>
    internal void Hover(IntPtr recognizer, IntPtr view)
    {
        var isOver = UIGestureRecognizer.StateOf(recognizer) is UIGestureRecognizerState.Began
            or UIGestureRecognizerState.Changed;
        if (_held != InputModifiers.None)
        {
            // It goes on as the touch of its button.
            return;
        }

        Report(isOver ? RawPointerEventType.Move : RawPointerEventType.LeaveWindow, MouseButtons.None,
            UIGestureRecognizer.LocationIn(recognizer, view),
            input.Read(UIGestureRecognizer.ModifierFlagsOf(recognizer)), unchecked((uint)Environment.TickCount64));
    }

    /// <summary>What the touch of its buttons did; they are one touch, down until all are up.</summary>
    internal void Take(IntPtr touch, IntPtr uiEvent, IntPtr view, RawPointerEventType type)
    {
        var location = UITouch.LocationIn(touch, view);
        var keys = input.Read(UIEvent.ModifierFlagsOf(uiEvent));
        var time = unchecked((uint)(ulong)(UITouch.TimestampOf(touch) * 1000));
        if (type == RawPointerEventType.Cancel)
        {
            _held = InputModifiers.None;
            Report(type, MouseButtons.None, location, keys, time);
            return;
        }

        var held = type == RawPointerEventType.Up ? InputModifiers.None : Read(UIEvent.ButtonsOf(uiEvent));
        if (held == _held)
        {
            Report(RawPointerEventType.Move, MouseButtons.None, location, keys, time);
            return;
        }

        Press(MouseButtons.Left, InputModifiers.LeftMouseButton);
        Press(MouseButtons.Right, InputModifiers.RightMouseButton);
        Press(MouseButtons.Middle, InputModifiers.MiddleMouseButton);

        void Press(MouseButtons button, InputModifiers modifier)
        {
            if (((held ^ _held) & modifier) == 0)
            {
                return;
            }

            _held ^= modifier;
            Report((held & modifier) != 0 ? RawPointerEventType.Down : RawPointerEventType.Up, button, location, keys,
                time);
        }
    }

    private void Report(RawPointerEventType type, MouseButtons button, CGPoint location, InputModifiers keys, uint time)
    {
        if (type == RawPointerEventType.Down)
        {
            text.Leave();
        }

        var position = new Vector2<double>(location.X, location.Y);
        var told = new RawPointerEventArgs(type, window, position, keys | _held, time) { ChangedButton = button };
        context.Dispatcher.Post(() =>
        {
            if (window.IsClosed)
            {
                return;
            }

            input.MoveTo(window.PointToScreen(position), window.DpiScale.X);
            context.Pointers.ProcessEvent(told);
            text.FollowPointer(told);
        });
    }

    private static InputModifiers Read(UIEventButtonMask buttons) =>
        (buttons.HasFlag(UIEventButtonMask.Primary) ? InputModifiers.LeftMouseButton : InputModifiers.None) |
        (buttons.HasFlag(UIEventButtonMask.Secondary) ? InputModifiers.RightMouseButton : InputModifiers.None) |
        (buttons.HasFlag(UIEventButtonMask.Middle) ? InputModifiers.MiddleMouseButton : InputModifiers.None);
}
