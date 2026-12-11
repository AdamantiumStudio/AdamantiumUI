using Adamantium.UI.Core.Media.Animation;

namespace Adamantium.UI.Core.Media;

/// <summary>Which of an instance's clocks a fill flows with.</summary>
public enum FlowClockKind
{
    /// <summary>The clock animated noise flows at: noise brushes, living auras.</summary>
    Noise,

    /// <summary>The clock animated fractals morph at.</summary>
    Fractal
}

/// <summary>The flow clock of an element's instance, held by the element for a fill it draws from code - a noise brush
/// made in its <c>OnRender</c>, which no property of it holds and so no element holds the clock for. The element holds it
/// while it shows the fill (<see cref="Hold"/>) and lets it go after (<see cref="LetGo"/>), and gives it to the fill as
/// its <c>Clock</c>. One in no instance's tree takes the clock once it joins one.</summary>
public sealed class FlowClock
{
    private readonly IFundamentalUIComponent _owner;
    private readonly FlowClockKind _kind;
    private PhaseClock _held;
    private bool _wanted;
    private double? _speed;

    /// <param name="owner">The element drawing the fill: the clock is its instance's.</param>
    /// <param name="kind">Which of the instance's clocks.</param>
    public FlowClock(IFundamentalUIComponent owner, FlowClockKind kind)
    {
        _owner = owner;
        _kind = kind;
    }

    /// <summary>The phase the fill reads now; 0 while the element is in no instance.</summary>
    public double Time => AnimationManager.Of(_owner) is { } animations ? ClockOf(animations).Time : 0;

    /// <summary>The speed the fill flows at, given to the clock while it is held.</summary>
    public double Speed
    {
        set
        {
            _speed = value;
            _owner.RunOnUIThread(GiveSpeed);
        }
    }

    /// <summary>Holds the clock: it advances on each frame of the element's instance until <see cref="LetGo"/>.</summary>
    public void Hold()
    {
        _wanted = true;
        _owner.RunOnUIThread(Take);
    }

    /// <summary>Lets the clock go: it stops once nothing else holds it.</summary>
    public void LetGo()
    {
        _wanted = false;
        _owner.RunOnUIThread(Give);
    }

    private PhaseClock ClockOf(AnimationManager animations) =>
        _kind == FlowClockKind.Fractal ? animations.FractalClock : animations.NoiseClock;

    // On the element's loop: its instance's clock, unless held already or let go meanwhile.
    private void Take()
    {
        if (!_wanted || _held != null) return;
        if (AnimationManager.Of(_owner) is not { } animations)
        {
            _owner.PostToLoop(Take);
            return;
        }

        _held = ClockOf(animations);
        if (_speed is { } speed) _held.Speed = speed;
        _held.Acquire();
    }

    private void Give()
    {
        if (_wanted || _held == null) return;
        _held.Release();
        _held = null;
    }

    private void GiveSpeed()
    {
        if (_held != null && _speed is { } speed) _held.Speed = speed;
    }
}
