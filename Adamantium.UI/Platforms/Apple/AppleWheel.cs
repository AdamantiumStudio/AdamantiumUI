using System;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;

namespace Adamantium.UI.Platforms.Apple;

/// <summary>The wheel over one window: turned by the user, or by what fingers do on a trackpad where nothing takes the
/// gesture itself.</summary>
internal sealed class AppleWheel(IUIContext context)
{
    /// <summary>How far a whole notch scrolls, in points.</summary>
    internal const double PointsPerNotch = 40;

    private const int Notch = 120;

    private double _pinchNotches;

    /// <summary>Turns the wheel by as much as the content is to move right and down, in points.</summary>
    internal void Turn(IWindow window, Vector2<double> scrolled, Vector2<double> position, InputModifiers modifiers,
        uint time)
    {
        var down = (int)Math.Round(scrolled.Y * Notch / PointsPerNotch);
        var across = (int)Math.Round(-scrolled.X * Notch / PointsPerNotch);
        if (down != 0)
        {
            context.Pointers.ProcessEvent(new RawPointerWheelEventArgs(down, window, position, modifiers, time));
        }

        if (across != 0 && !window.IsClosed)
        {
            context.Pointers.ProcessEvent(
                new RawPointerWheelEventArgs(across, window, position, modifiers, time, isHorizontal: true));
        }
    }

    /// <summary>What takes no pinch is zoomed by it as by the wheel with Control: a whole notch for every tenth, as
    /// some step once for every event, however small.</summary>
    internal void TurnByPinch(RawTrackpadEventArgs pinch)
    {
        if (pinch.Type == RawTrackpadEventType.Started)
        {
            _pinchNotches = 0;
        }

        _pinchNotches += Math.Log(pinch.Scale) / Math.Log(1.1);
        var notches = (int)Math.Truncate(_pinchNotches);
        if (notches == 0)
        {
            return;
        }

        _pinchNotches -= notches;
        context.Pointers.ProcessEvent(new RawPointerWheelEventArgs(notches * Notch, pinch.RootComponent, pinch.Position,
            pinch.InputModifiers | InputModifiers.LeftControl, pinch.Timestamp));
    }
}
