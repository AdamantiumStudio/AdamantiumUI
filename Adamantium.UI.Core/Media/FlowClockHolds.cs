using System;
using System.Collections.Generic;
using System.Threading;
using Adamantium.UI.Core.Media.Animation;

namespace Adamantium.UI.Core.Media;

/// <summary>The clocks a fill that flows holds for the elements drawing it - a noise brush, a fractal, a living aura: each
/// element's instance's clock, held while the fill flows, so every instance drawing it advances it on its own frames.
/// An element in no instance's tree holds one once it joins.</summary>
internal sealed class FlowClockHolds
{
    private readonly Func<AnimationManager, PhaseClock> _clockOf;
    private readonly Lock _sync = new();
    private readonly HashSet<IFundamentalUIComponent> _owners = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<IFundamentalUIComponent, PhaseClock> _held = new(ReferenceEqualityComparer.Instance);
    private bool _flowing;
    // None until the fill gives one: a fill without a speed of its own flows at what the clock has.
    private double? _speed;

    /// <param name="clockOf">Which of an instance's clocks the fill flows with.</param>
    public FlowClockHolds(Func<AnimationManager, PhaseClock> clockOf)
    {
        _clockOf = clockOf;
    }

    /// <summary>The phase the fill reads now: the clock of one of the instances drawing it; 0 while none does.</summary>
    public double Time
    {
        get
        {
            lock (_sync)
            {
                foreach (var owner in _owners)
                {
                    if (AnimationManager.Of(owner) is { } animations)
                    {
                        return _clockOf(animations).Time;
                    }
                }
            }

            return 0;
        }
    }

    /// <summary>Whether an element drawing the fill is in an instance, whose clock <see cref="Time"/> reads.</summary>
    public bool HasInstance
    {
        get
        {
            lock (_sync)
            {
                foreach (var owner in _owners)
                {
                    if (AnimationManager.Of(owner) != null) return true;
                }
            }

            return false;
        }
    }

    /// <summary>The speed the fill flows at, given to every clock it holds.</summary>
    public double Speed
    {
        set
        {
            List<IFundamentalUIComponent> holders;
            lock (_sync)
            {
                _speed = value;
                holders = [.. _held.Keys];
            }

            foreach (var owner in holders)
            {
                owner.RunOnUIThread(() => SetSpeed(owner));
            }
        }
    }

    /// <summary><paramref name="owner"/> draws the fill now: it holds its instance's clock while the fill flows.</summary>
    public void Join(IFundamentalUIComponent owner)
    {
        bool flowing;
        lock (_sync)
        {
            if (!_owners.Add(owner)) return;
            flowing = _flowing;
        }

        if (flowing) owner.RunOnUIThread(() => Hold(owner));
    }

    /// <summary><paramref name="owner"/> draws the fill no more: the clock it held goes.</summary>
    public void Leave(IFundamentalUIComponent owner)
    {
        lock (_sync)
        {
            if (!_owners.Remove(owner)) return;
        }

        owner.RunOnUIThread(() => Let(owner));
    }

    /// <summary>The fill starts or stops flowing: every element drawing it takes its clock, or lets it go.</summary>
    public void Flow(bool flowing)
    {
        List<IFundamentalUIComponent> owners;
        lock (_sync)
        {
            if (_flowing == flowing) return;
            _flowing = flowing;
            owners = [.. _owners];
        }

        foreach (var owner in owners)
        {
            owner.RunOnUIThread(flowing ? () => Hold(owner) : () => Let(owner));
        }
    }

    // On the owner's loop: its instance's clock, unless it holds one already, the fill stopped, or the owner left.
    private void Hold(IFundamentalUIComponent owner)
    {
        if (AnimationManager.Of(owner) is not { } animations)
        {
            owner.PostToLoop(() => Hold(owner));
            return;
        }

        PhaseClock clock;
        double? speed;
        lock (_sync)
        {
            if (!_flowing || !_owners.Contains(owner) || _held.ContainsKey(owner)) return;
            clock = _clockOf(animations);
            _held[owner] = clock;
            speed = _speed;
        }

        if (speed is { } given) clock.Speed = given;
        clock.Acquire();
    }

    private void Let(IFundamentalUIComponent owner)
    {
        PhaseClock clock;
        lock (_sync)
        {
            if (!_held.Remove(owner, out clock)) return;
        }

        clock.Release();
    }

    private void SetSpeed(IFundamentalUIComponent owner)
    {
        PhaseClock clock;
        double? speed;
        lock (_sync)
        {
            if (!_held.TryGetValue(owner, out clock)) return;
            speed = _speed;
        }

        if (speed is { } given) clock.Speed = given;
    }
}
