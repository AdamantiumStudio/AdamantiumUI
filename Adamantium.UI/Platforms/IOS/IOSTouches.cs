using System;
using System.Collections.Generic;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.IOS.UIKit;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The fingers and the pencil on one window, and the pencil held close above it, as pointers of its elements.
/// </summary>
internal sealed class IOSTouches(IWindow window, IUIContext context, IOSInput input, IOSWindowCarrier carrier,
    IOSTextInput text)
{
    private const uint NoPointer = 0;

    // By UIKit's object, which is the same one for as long as the finger is down.
    private readonly Dictionary<IntPtr, uint> _pointers = [];
    private uint _firstFinger;
    private uint _pencilInAir = NoPointer;
    private bool _isPencilDown;

    /// <summary>Whether a finger or the pencil is on the window.</summary>
    internal bool AreDown => _pointers.Count > 0;

    /// <summary>Hands on what one touch did; main thread.</summary>
    internal void Take(IntPtr touch, IntPtr uiEvent, IntPtr view, RawPointerEventType type)
    {
        var isPencil = UITouch.TypeOf(touch) == UITouchType.Pencil;
        var keys = input.Read(UIEvent.ModifierFlagsOf(uiEvent));
        if (type == RawPointerEventType.Down)
        {
            PutDown(touch, view, keys, isPencil);
        }

        if (!_pointers.TryGetValue(touch, out var id))
        {
            return;
        }

        if (type is RawPointerEventType.Up or RawPointerEventType.Cancel)
        {
            _pointers.Remove(touch);
            _isPencilDown &= !isPencil;
        }

        if (isPencil && type is RawPointerEventType.Move or RawPointerEventType.Up)
        {
            // It is measured more often than UIKit tells of it, and a line drawn needs every place it was at.
            var measured = UIEvent.CoalescedTouchesOf(uiEvent, touch);
            for (var index = 0; index < NSArray.CountOf(measured) - 1; index++)
            {
                Tell(NSArray.ObjectAt(measured, index), id, view, keys, isPencil, RawPointerEventType.Move);
            }
        }

        Tell(touch, id, view, keys, isPencil, type);
    }

    /// <summary>A step of the pencil's way above the window (<see cref="UIHoverGestureRecognizer"/>).</summary>
    internal void Hover(IntPtr recognizer, IntPtr view)
    {
        var isInAir = !_isPencilDown && UIGestureRecognizer.StateOf(recognizer) is UIGestureRecognizerState.Began
            or UIGestureRecognizerState.Changed;
        if (!isInAir && _pencilInAir == NoPointer)
        {
            return;
        }

        if (_pencilInAir == NoPointer)
        {
            _pencilInAir = input.NumberTouch();
        }

        var told = CreatePencil(isInAir ? RawPointerEventType.Move : RawPointerEventType.LeaveWindow, _pencilInAir,
            UIGestureRecognizer.LocationIn(recognizer, view),
            input.Read(UIGestureRecognizer.ModifierFlagsOf(recognizer)), unchecked((uint)Environment.TickCount64),
            ReadPencil(UIHoverGestureRecognizer.AltitudeOf(recognizer),
                UIHoverGestureRecognizer.AzimuthIn(recognizer, view), UIHoverGestureRecognizer.RollOf(recognizer), 0));
        if (!isInAir)
        {
            _pencilInAir = NoPointer;
        }

        Post(told);
    }

    /// <summary>The window closes: what is still on it presses nothing.</summary>
    internal void LetGo()
    {
        foreach (var id in _pointers.Values)
        {
            Cancel(id);
        }

        _pointers.Clear();
        _isPencilDown = false;
        if (_pencilInAir != NoPointer)
        {
            Cancel(_pencilInAir);
            _pencilInAir = NoPointer;
        }
    }

    // A pencil that was above the window goes on as the same pointer.
    private void PutDown(IntPtr touch, IntPtr view, InputModifiers keys, bool isPencil)
    {
        var added = isPencil && _pencilInAir != NoPointer ? _pencilInAir : input.NumberTouch();
        var fingers = _pointers.Count - (_isPencilDown ? 1 : 0);
        _pointers[touch] = added;
        text.Leave();
        if (!isPencil)
        {
            _firstFinger = fingers == 0 ? added : _firstFinger;
            return;
        }

        _isPencilDown = true;
        _pencilInAir = NoPointer;

        // A pen is over what it presses: not every pencil is told of before it touches.
        Tell(touch, added, view, keys, true, RawPointerEventType.Move);
    }

    private void Tell(IntPtr touch, uint id, IntPtr view, InputModifiers keys, bool isPencil, RawPointerEventType type)
    {
        var location = UITouch.LocationIn(touch, view);
        var time = unchecked((uint)(ulong)(UITouch.TimestampOf(touch) * 1000));
        if (isPencil)
        {
            // UIKit's force of 1 is that of an average touch, and a hand hardly goes past 2 of the 4 it measures. Not
            // every pencil measures it.
            var force = UITouch.MaximumForceOf(touch) > 0 ? UITouch.ForceOf(touch) : 1;
            var pressure = Math.Min(force * PointerPointProperties.DefaultPressure, 1);
            Post(CreatePencil(type, id, location, keys, time,
                ReadPencil(UITouch.AltitudeOf(touch), UITouch.AzimuthIn(touch, view), UITouch.RollOf(touch), pressure)));
            return;
        }

        Post(new RawPointerEventArgs(type, window, new Vector2<double>(location.X, location.Y), keys, time)
        {
            PointerId = id,
            PointerType = PointerType.Touch,
            IsPrimary = id == _firstFinger,
            Properties = ReadFinger(touch)
        });
    }

    private RawPointerEventArgs CreatePencil(RawPointerEventType type, uint id, CGPoint location, InputModifiers keys,
        uint time, PointerPointProperties properties) =>
        new(type, window, new Vector2<double>(location.X, location.Y), keys, time)
        {
            PointerId = id,
            PointerType = PointerType.Pen,
            IsPrimary = true,
            Properties = properties
        };

    private void Post(RawPointerEventArgs told)
    {
        // Now: the window itself may be carried on before this is handed on.
        var onScreen = window.PointToScreen(told.Position);
        context.Dispatcher.Post(() => Hand(told, onScreen));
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
            // In the air again it is a new pointer.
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
        return new PointerPointProperties
        {
            Pressure = PointerPointProperties.DefaultPressure,
            ContactRect = new Rect(0, 0, width, width)
        };
    }

    // How far it leans, and where to, as degrees to the right and down.
    private static PointerPointProperties ReadPencil(double altitude, double azimuth, double roll, double pressure)
    {
        var (sine, cosine) = Math.SinCos(azimuth);
        var lean = 1 / Math.Tan(Math.Max(altitude, 0.01));
        var turn = double.Ieee754Remainder(roll - Math.PI, Math.Tau) + Math.PI;
        return new PointerPointProperties
        {
            Pressure = (float)pressure,
            XTilt = (float)double.RadiansToDegrees(Math.Atan(cosine * lean)),
            YTilt = (float)double.RadiansToDegrees(Math.Atan(sine * lean)),
            Twist = (float)double.RadiansToDegrees(turn),
            ContactRect = Rect.Empty
        };
    }
}
