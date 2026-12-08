using Adamantium.UI.Core.Media.Animation;

namespace Adamantium.UI.Core.Media;

/// <summary>A phase an instance's animated fills flow at - its noise, its fractals: advanced on each frame of its loop
/// while anything holds it (<see cref="Acquire"/>/<see cref="Release"/>). Its endless ticker keeps the frames coming
/// without dirtying the scene.</summary>
internal sealed class PhaseClock
{
    private readonly AnimationManager _animations;
    private int _active;
    private bool _registered;

    internal PhaseClock(AnimationManager animations)
    {
        _animations = animations;
    }

    /// <summary>The PHASE (not raw seconds): accumulates delta*Speed each frame. Read by the render thread each draw.</summary>
    public double Time { get; internal set; }

    /// <summary>Current speed the phase advances at; an animating fill sets it from its own. Changing it changes the RATE
    /// the phase grows, never the phase itself - so a speed change accelerates/decelerates the flow instead of jumping it.
    /// (One speed per clock: fills with different speeds share the last.)</summary>
    public double Speed { get; set; } = 1.0;

    /// <summary>Whether <see cref="Time"/> is moving: its ticker runs and the speed is not zero.</summary>
    public bool Advancing => _registered && Speed != 0;

    /// <summary>A fill that flows appeared: bump the count and (lazily) start the ticker.</summary>
    public void Acquire()
    {
        _active++;
        if (_registered) return;
        _registered = true;
        // The ticker returns TRUE when done (dropped); FALSE keeps it. It advances Time while anything holds the clock;
        // when the count hits zero it stops, so the loop can idle.
        _animations.AddEndlessTicker(delta =>
        {
            Time += delta * Speed;
            if (_active > 0) return false;
            _registered = false;
            return true;
        });
    }

    /// <summary>A fill that flowed went away (its flow off, or it was let go).</summary>
    public void Release()
    {
        if (_active > 0) _active--;
    }

    /// <summary>The animation manager dropped every ticker, this one's too: start from nothing.</summary>
    public void Reset()
    {
        _active = 0;
        _registered = false;
        Speed = 1.0;
    }
}
