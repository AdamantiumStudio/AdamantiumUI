using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.QuartzCore;
using Adamantium.IOS.UIKit;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Platforms.Apple;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>What fingers do on a trackpad over one window, and the wheel of a mouse. UIKit tells nothing once the
/// fingers are off, so what they threw glides on from here. Main thread.</summary>
internal sealed class IOSTrackpad(IWindow window, IUIContext context, IOSInput input)
{
    private const double SmallestPinch = 0.01;

    // The speed UIKit's own lists stop at, in points a second.
    private const double SlowestGlide = 15;

    private readonly AppleWheel _wheel = new(context);
    private Vector2<double> _panned;
    private Vector2<double> _turned;
    private double _pinched;
    private double _rotated;
    private IntPtr _glide;
    private Vector2<double> _speed;
    private double _shownAt;
    private Vector2<double> _position;
    private InputModifiers _modifiers;

    /// <summary>A step of a pan (<see cref="UIPanGestureRecognizer"/>) of fingers on the trackpad.</summary>
    internal void Pan(IntPtr recognizer, IntPtr view)
    {
        if (TypeOf(recognizer) is not { } type)
        {
            return;
        }

        StopGliding();
        var moved = NoteScroll(recognizer, view, ref _panned);

        // Fingers that rested and go on begin a pan with all they went before: nothing is to jump by it.
        Scroll(type, type == RawTrackpadEventType.Started ? Vector2<double>.Zero : moved);
        var speed = ToVector(UIPanGestureRecognizer.VelocityIn(recognizer, view));
        if (UIGestureRecognizer.StateOf(recognizer) == UIGestureRecognizerState.Ended && speed.Length() > SlowestGlide)
        {
            _speed = speed;
            _shownAt = 0;
            _glide = CADisplayLink.Start(view, IOSGestureMethods.GlideAction);
        }
    }

    /// <summary>A step of a pan made by a wheel, notch by notch.</summary>
    internal void Turn(IntPtr recognizer, IntPtr view)
    {
        StopGliding();
        var scrolled = NoteScroll(recognizer, view, ref _turned);
        var (position, modifiers, time) = (_position, _modifiers, Now);
        Post(() => _wheel.Turn(window, scrolled, position, modifiers, time));
    }

    /// <summary>A step of a pinch (<see cref="UIPinchGestureRecognizer"/>).</summary>
    internal void Pinch(IntPtr recognizer, IntPtr view)
    {
        if (TypeOf(recognizer) is not { } type)
        {
            return;
        }

        StopGliding();
        Note(recognizer, view);
        if (type == RawTrackpadEventType.Started)
        {
            _pinched = 1;
        }

        var pinched = Math.Max(UIPinchGestureRecognizer.ScaleOf(recognizer), SmallestPinch);
        var pinch = new RawTrackpadEventArgs(type, ManipulationKinds.Pinch, window, _position, _modifiers, Now)
        {
            Scale = pinched / _pinched
        };
        _pinched = pinched;
        Post(() =>
        {
            if (!context.Pointers.ProcessTrackpad(pinch))
            {
                _wheel.TurnByPinch(pinch);
            }
        });
    }

    /// <summary>A step of two fingers turning (<see cref="UIRotationGestureRecognizer"/>).</summary>
    internal void Rotate(IntPtr recognizer, IntPtr view)
    {
        if (TypeOf(recognizer) is not { } type)
        {
            return;
        }

        Note(recognizer, view);
        if (type == RawTrackpadEventType.Started)
        {
            _rotated = 0;
        }

        var rotated = UIRotationGestureRecognizer.RotationOf(recognizer);
        var turn = new RawTrackpadEventArgs(type, ManipulationKinds.Rotate, window, _position, _modifiers, Now)
        {
            Rotation = double.RadiansToDegrees(rotated - _rotated)
        };
        _rotated = rotated;
        Post(() => context.Pointers.ProcessTrackpad(turn));
    }

    /// <summary>The next frame of what glides on; <paramref name="link"/> is the <see cref="CADisplayLink"/>.</summary>
    internal void Glide(IntPtr link)
    {
        var shownAt = CADisplayLink.TargetTimestampOf(link);
        var elapsed = shownAt - (_shownAt == 0 ? CADisplayLink.TimestampOf(link) : _shownAt);
        _shownAt = shownAt;
        var left = Math.Exp(-PanInertia.ListFriction * elapsed);
        var moved = _speed * ((1 - left) / PanInertia.ListFriction);
        _speed *= left;
        Scroll(RawTrackpadEventType.Inertia, moved);
        if (_speed.Length() < SlowestGlide)
        {
            StopGliding();
        }
    }

    /// <summary>Stops what glides, as anything put on it does.</summary>
    internal void StopGliding()
    {
        if (_glide != IntPtr.Zero)
        {
            CADisplayLink.Stop(_glide);
            _glide = IntPtr.Zero;
        }
    }

    private static uint Now => unchecked((uint)Environment.TickCount64);

    private void Scroll(RawTrackpadEventType type, Vector2<double> moved)
    {
        var pan = new RawTrackpadEventArgs(type, ManipulationKinds.Pan, window, _position, _modifiers, Now)
        {
            Translation = moved
        };
        Post(() =>
        {
            if (!context.Pointers.ProcessTrackpad(pan))
            {
                _wheel.Turn(window, moved, pan.Position, pan.InputModifiers, pan.Timestamp);
            }
        });
    }

    // How far it scrolled since `scrolled`, which becomes how far it has in all. UIKit moves the place of the gesture
    // along with it, while the pointer, and what it scrolls, stands still. Not reset: UIKit would forget the speed.
    private Vector2<double> NoteScroll(IntPtr recognizer, IntPtr view, ref Vector2<double> scrolled)
    {
        var last = UIGestureRecognizer.StateOf(recognizer) == UIGestureRecognizerState.Began
            ? Vector2<double>.Zero
            : scrolled;
        scrolled = ToVector(UIPanGestureRecognizer.TranslationIn(recognizer, view));
        Note(recognizer, view);
        _position -= scrolled;
        return scrolled - last;
    }

    private void Note(IntPtr recognizer, IntPtr view)
    {
        _position = ToVector(UIGestureRecognizer.LocationIn(recognizer, view));
        _modifiers = input.Read(UIGestureRecognizer.ModifierFlagsOf(recognizer));
    }

    private void Post(Action act) => context.Dispatcher.Post(() =>
    {
        if (!window.IsClosed)
        {
            act();
        }
    });

    private static Vector2<double> ToVector(CGPoint point) => new(point.X, point.Y);

    private static RawTrackpadEventType? TypeOf(IntPtr recognizer) => UIGestureRecognizer.StateOf(recognizer) switch
    {
        UIGestureRecognizerState.Began => RawTrackpadEventType.Started,
        UIGestureRecognizerState.Changed => RawTrackpadEventType.Delta,
        UIGestureRecognizerState.Ended or UIGestureRecognizerState.Canceled => RawTrackpadEventType.Completed,
        _ => null
    };
}
