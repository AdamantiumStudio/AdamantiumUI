using System;
using System.Collections.Generic;
using Adamantium.IOS.UIKit;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The fingers and the pencil on one window, as pointers of its elements.</summary>
internal sealed class IOSTouches(IWindow window, IUIContext context, IOSInput input, IOSWindowCarrier carrier,
    IOSTextInput text)
{
    // By UIKit's object, which is the same one for as long as the finger is down.
    private readonly Dictionary<IntPtr, uint> _pointers = [];
    private uint _firstFinger;

    /// <summary>Whether a finger or the pencil is on the window.</summary>
    internal bool AreDown => _pointers.Count > 0;

    /// <summary>Hands on what one touch did; main thread.</summary>
    internal void Take(IntPtr touch, IntPtr uiEvent, IntPtr view, RawPointerEventType type)
    {
        if (type == RawPointerEventType.Down)
        {
            var added = input.NumberTouch();
            _firstFinger = _pointers.Count == 0 ? added : _firstFinger;
            _pointers[touch] = added;
            text.Leave();
        }

        if (!_pointers.TryGetValue(touch, out var id))
        {
            return;
        }

        if (type is RawPointerEventType.Up or RawPointerEventType.Cancel)
        {
            _pointers.Remove(touch);
        }

        var isPencil = UITouch.TypeOf(touch) == UITouchType.Pencil;
        var location = UITouch.LocationIn(touch, view);
        var position = new Vector2<double>(location.X, location.Y);
        var keys = input.Read(UIEvent.ModifierFlagsOf(uiEvent));
        var time = unchecked((uint)(ulong)(UITouch.TimestampOf(touch) * 1000));
        var told = new RawPointerEventArgs(type, window, position, keys, time)
        {
            PointerId = id,
            PointerType = isPencil ? PointerType.Pen : PointerType.Touch,
            IsPrimary = id == _firstFinger,
            Properties = isPencil ? ReadPencil(touch, view) : ReadFinger(touch)
        };

        // Now: the window itself may be carried on before this is handed on.
        var onScreen = window.PointToScreen(position);
        context.Dispatcher.Post(() => Hand(told, onScreen));
    }

    /// <summary>The window closes: what is still on it presses nothing.</summary>
    internal void LetGo()
    {
        foreach (var id in _pointers.Values)
        {
            Cancel(id);
        }

        _pointers.Clear();
    }

    private void Hand(RawPointerEventArgs told, PixelPoint onScreen)
    {
        if (window.IsClosed)
        {
            // Its press may have been handed on while the window was there.
            Cancel(told.PointerId);
            return;
        }

        input.MoveTo(onScreen, window.DpiScale.X);
        carrier.Pass(told, onScreen, context.Pointers);
        text.FollowPointer(told);
        if (told is { PointerType: PointerType.Pen, EventType: RawPointerEventType.Up })
        {
            // A pencil in the air is told of no more, and the next time it is a new pointer.
            context.Pointers.ProcessEvent(EndOf(told.PointerId, PointerType.Pen, RawPointerEventType.LeaveWindow));
        }
    }

    private void Cancel(uint id) =>
        carrier.Pass(EndOf(id, PointerType.Touch, RawPointerEventType.Cancel), input.Position, context.Pointers);

    private RawPointerEventArgs EndOf(uint id, PointerType pointer, RawPointerEventType type) =>
        new(type, window, Vector2<double>.Zero, InputModifiers.None, unchecked((uint)Environment.TickCount64))
        {
            PointerId = id,
            PointerType = pointer
        };

    private static PointerPointProperties ReadFinger(IntPtr touch)
    {
        var width = 2 * UITouch.RadiusOf(touch);
        return new PointerPointProperties { Pressure = 0.5f, ContactRect = new Rect(0, 0, width, width) };
    }

    // How far it leans, and where to, as degrees to the right and down.
    private static PointerPointProperties ReadPencil(IntPtr touch, IntPtr view)
    {
        var (sine, cosine) = Math.SinCos(UITouch.AzimuthIn(touch, view));
        var lean = 1 / Math.Tan(Math.Max(UITouch.AltitudeOf(touch), 0.01));
        var hardest = UITouch.MaximumForceOf(touch);
        var turn = double.Ieee754Remainder(UITouch.RollOf(touch) - Math.PI, Math.Tau) + Math.PI;
        return new PointerPointProperties
        {
            Pressure = hardest > 0 ? (float)(UITouch.ForceOf(touch) / hardest) : 0.5f,
            XTilt = (float)double.RadiansToDegrees(Math.Atan(cosine * lean)),
            YTilt = (float)double.RadiansToDegrees(Math.Atan(sine * lean)),
            Twist = (float)double.RadiansToDegrees(turn),
            ContactRect = Rect.Empty
        };
    }
}
