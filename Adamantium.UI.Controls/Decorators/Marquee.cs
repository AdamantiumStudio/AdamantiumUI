using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.Decorators;

/// <summary>Running text, as players show a song too long for its place: its <see cref="Decorator.Child"/> - a
/// <c>TextBlock</c> most often - laid out as wide as it is, and where it is wider than the marquee, moved across it: held
/// at its beginning for <see cref="Pause"/>, moved at <see cref="Speed"/> until its end shows, held there, and back to its
/// beginning, again and again. One that fits stands still; another child, or the child of another width - the next song
/// - begins at its beginning. What goes past the marquee's edges is cut off there: its <see cref="Decorator.Padding"/> is
/// room the text runs through inside them; room outside them is a margin's.</summary>
public class Marquee : Decorator
{
    public static readonly AdamantiumProperty SpeedProperty = AdamantiumProperty.Register(nameof(Speed),
        typeof(double), typeof(Marquee), new PropertyMetadata(30.0, OnRunChanged));

    public static readonly AdamantiumProperty PauseProperty = AdamantiumProperty.Register(nameof(Pause),
        typeof(TimeSpan), typeof(Marquee), new PropertyMetadata(TimeSpan.FromSeconds(1.5), OnRunChanged));

    // Of the run there is now: the time into it, and how far the child is moved.
    private double _time;
    private double _offset;
    // The child laid out last, and how wide it was: another, or another width, begins its run anew.
    private IMeasurableComponent _laidChild;
    private double _laidWidth;
    private bool _isTicking;
    // AnimationManager.Resets when the ticker was added: a reset drops every ticker, and this one is added again.
    private long _tickingSince;

    public Marquee()
    {
        ClipToBounds = true;
    }

    /// <summary>How fast the child moves, in DIPs a second; 0, less, or no number holds it at its beginning.</summary>
    public double Speed
    {
        get => GetValue<double>(SpeedProperty);
        set => SetValue(SpeedProperty, value);
    }

    /// <summary>How long it is held at its beginning, and at its end.</summary>
    public TimeSpan Pause
    {
        get => GetValue<TimeSpan>(PauseProperty);
        set => SetValue(PauseProperty, value);
    }

    /// <summary>How much wider the child is than the room it has; 0 where it fits.</summary>
    internal double Overflow { get; private set; }

    /// <summary>How far the child is moved to the left now.</summary>
    internal double Offset => _offset;

    // A speed it moves at: none of a speed of 0, less, or no finite number.
    private double MovingSpeed => Speed is > 0 and var speed && double.IsFinite(speed) ? speed : 0;

    private double HoldTime => Math.Max(0, Pause.TotalSeconds) is var pause && double.IsFinite(pause) ? pause : 0;

    // The child's text, or whatever it says of itself, answers for it.
    protected override AutomationPeer OnCreateAutomationPeer() => null;

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        var child = Child;
        var padding = Padding;
        if (child == null)
        {
            return new Size<double>(padding.Left + padding.Right, padding.Top + padding.Bottom);
        }

        // As wide as it is: what does not fit is moved across, not wrapped or cut short.
        var inner = availableSize.Deflate(padding);
        child.Measure(new Size<double>(double.PositiveInfinity, inner.Height));
        var desired = child.DesiredSize;
        return new Size<double>(Math.Min(desired.Width, inner.Width), desired.Height).Inflate(padding);
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        var child = Child;
        if (child == null)
        {
            _laidChild = null;
            return finalSize;
        }

        var width = child.DesiredSize.Width;
        if (!ReferenceEquals(child, _laidChild) || width != _laidWidth)
        {
            _laidChild = child;
            _laidWidth = width;
            Restart();
        }

        var room = new Rect(finalSize).Deflate(Padding);
        Overflow = Math.Max(0, width - room.Width);
        if (Overflow == 0)
        {
            Restart();
            child.Arrange(room);
            return finalSize;
        }

        _offset = Math.Min(_offset, Overflow);
        child.Arrange(new Rect(room.X - _offset, room.Y, width, room.Height));
        Tick();
        return finalSize;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Tick();
    }

    /// <summary>Moves the run on by <paramref name="seconds"/>: held, moved, held, back to the beginning. Whether the
    /// child moved.</summary>
    internal bool Advance(double seconds)
    {
        var speed = MovingSpeed;
        if (Overflow == 0 || speed == 0)
        {
            _time = 0;
            return SetOffset(0);
        }

        var pause = HoldTime;
        var run = pause + Overflow / speed + pause;
        _time = (_time + (double.IsFinite(seconds) ? Math.Max(0, seconds) : 0)) % run;
        return SetOffset(_time <= pause ? 0 : Math.Min(Overflow, (_time - pause) * speed));
    }

    // Another speed or pause: the run goes on from where the child is, not from where the time would put it now.
    private static void OnRunChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var marquee = (Marquee)component;
        var speed = marquee.MovingSpeed;
        if (speed == 0)
        {
            marquee.Restart();
        }
        else if (marquee._offset > 0)
        {
            marquee._time = marquee.HoldTime + marquee._offset / speed;
        }
        else
        {
            marquee._time = Math.Min(marquee._time, marquee.HoldTime);
        }

        marquee.Tick();
    }

    private void Restart()
    {
        _time = 0;
        SetOffset(0);
    }

    private bool SetOffset(double offset)
    {
        if (offset == _offset)
        {
            return false;
        }

        _offset = offset;
        InvalidateArrange();
        return true;
    }

    // Each frame while it is shown, too wide and moving: one that fits, stands still, or is hidden takes no frames. Shown
    // again, it is laid out again, and its arrangement takes them up.
    private bool WantsFrames =>
        IsAttachedToVisualTree && Visibility == Visibility.Visible && Overflow > 0 && MovingSpeed > 0;

    private void Tick()
    {
        if (_isTicking && _tickingSince == AnimationManager.Resets || !WantsFrames)
        {
            return;
        }

        _isTicking = true;
        _tickingSince = AnimationManager.Resets;
        var since = _tickingSince;
        AnimationManager.AddEndlessTicker(seconds =>
        {
            // One added again after a reset: the dropped one, were it called, leaves it to that one.
            if (since != _tickingSince)
            {
                return true;
            }

            var goesOn = WantsFrames;
            if (goesOn)
            {
                Advance(seconds);
            }

            _isTicking = goesOn;
            return !goesOn;
        });
    }
}
