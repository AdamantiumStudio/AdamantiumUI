using System;
using System.Collections.Generic;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Core.Media.Animation;

// (RenderDirty lives in the Adamantium.UI.Core namespace - same assembly.)

/// <summary>
/// The animation heartbeat of one UI instance: holds its running animations and advances them once per frame of its loop.
/// The loop calls <see cref="Tick"/> with the frame delta (see UIApplication.Update); animations register themselves via
/// <see cref="AnimatableUIComponent.BeginAnimation"/>, tickers through the element they belong to
/// (<see cref="IDispatcherComponent.AddTicker"/>). Minimal and allocation-light - finished animations are removed in
/// place, so an idle UI does no per-frame work.
/// </summary>
public sealed class AnimationManager
{
    private readonly IDispatcher _dispatcher;
    private readonly IUIContext _context;
    private readonly List<IRunningAnimation> _active = new();

    // Membership mirror of _active, for the O(1) "was this canceled mid-tick?" check. Tick used List.Contains, which is
    // a LINEAR scan - so a scene with N running animations cost O(N^2) comparisons PER FRAME (measured: 4606 pulsing
    // loading cards -> ~21M comparisons -> ~143 ms/frame, the bulk of the 60k-grid stall). Every mutation of _active goes
    // through the two helpers below so the two stay in lock-step.
    private readonly HashSet<IRunningAnimation> _activeSet = new();

    // Reused tick snapshot (_active.ToArray() allocated a fresh array every frame; see the iteration note in Tick).
    private readonly List<IRunningAnimation> _tickBuffer = new();
    private long _ticks;
    private long _resets;

    private readonly HashSet<object> _released = new(ReferenceEqualityComparer.Instance);
    private readonly List<AdamantiumComponent> _unheldTargets = new();

    // A target (a shared theme brush) may be animated by many trigger hosts; it stops only when the last host releases it.
    // Retain is idempotent per host.
    private readonly Dictionary<AdamantiumComponent, HashSet<object>> _holders = new();

    internal AnimationManager(IUIContext context)
    {
        _context = context;
        _dispatcher = context.Dispatcher;
        NoiseClock = new PhaseClock(this);
        FractalClock = new PhaseClock(this);
    }

    /// <summary>The animations of <paramref name="element"/>'s instance; none while it is in no instance's tree.</summary>
    public static AnimationManager Of(IFundamentalUIComponent element) => element?.UIContext?.Animations;

    /// <summary>The animations <paramref name="target"/> plays among: those of the instance of
    /// <see cref="ElementOf"/>.</summary>
    public static AnimationManager For(AdamantiumComponent target, IFundamentalUIComponent host) =>
        Of(ElementOf(target, host));

    /// <summary>The element whose instance <paramref name="target"/> animates in: its nearest element; for a target no
    /// element holds (a shared brush), <paramref name="host"/> - a trigger's - or else an element painting with it.
    /// </summary>
    public static IFundamentalUIComponent ElementOf(AdamantiumComponent target, IFundamentalUIComponent host) =>
        Data.BindingExpressionBase.NearestElement(target) ?? host ?? (target as Brush)?.AnyOwner;

    /// <summary>How many times <see cref="Tick"/> has run.</summary>
    public long Ticks => _ticks;

    /// <summary>How many times <see cref="Reset"/> has dropped every ticker - a ticker registered before the last one is
    /// gone.</summary>
    public long Resets => _resets;

    /// <summary>The phase the instance's animated noise flows at (noise brushes, a living aura).</summary>
    internal PhaseClock NoiseClock { get; }

    /// <summary>The phase the instance's animated fractals morph at.</summary>
    internal PhaseClock FractalClock { get; }

    private Compositor Compositor => _context.Compositor;

    /// <summary>Stops what runs for the elements <paramref name="gone"/>, released by the loop's discard queue.</summary>
    internal void StopReleasedOf(ReadOnlySpan<IFundamentalUIComponent> gone)
    {
        if (_active.Count == 0 && _holders.Count == 0)
        {
            return;
        }

        foreach (var component in gone)
        {
            _released.Add(component);
        }

        RemoveWhere(a => a.DirtyTarget is { } target && _released.Contains(target));

        foreach (var (target, holders) in _holders)
        {
            holders.RemoveWhere(_released.Contains);
            if (holders.Count == 0 || _released.Contains(target))
            {
                _unheldTargets.Add(target);
            }
        }

        foreach (var target in _unheldTargets)
        {
            _holders.Remove(target);
            Cancel(target);
        }

        _unheldTargets.Clear();
        _released.Clear();
    }

    private void Add(IRunningAnimation animation)
    {
        _active.Add(animation);
        _activeSet.Add(animation);
    }

    private void Remove(IRunningAnimation animation)
    {
        if (_activeSet.Remove(animation)) _active.Remove(animation);
    }

    /// <summary>Removes every matching animation (one compaction pass); returns how many went.</summary>
    private int RemoveWhere(Predicate<IRunningAnimation> match) => _active.RemoveAll(a =>
    {
        if (!match(a)) return false;
        _activeSet.Remove(a);
        (a as RunningKeyFrameAnimation)?.ReleaseComposited();
        return true;
    });

    /// <summary>True while any animation is in flight - the live designer polls this to decide whether to keep ticking.</summary>
    public bool HasActiveAnimations => _active.Count > 0;

    /// <summary>How many animations/tickers are running right now (incl. scroll-inertia tickers) - for diagnostics.</summary>
    public int ActiveCount => _active.Count;

    /// <summary>Drops every running animation without firing completion callbacks. The live designer calls this when it
    /// builds a fresh preview tree, so animations bound to the previous (discarded) tree don't linger and get advanced
    /// against dead controls on the next tick.</summary>
    public void Reset()
    {
        _resets++;
        _active.Clear();
        _activeSet.Clear();
        _holders.Clear();
        Compositor.Reset();
        NoiseClock.Reset();
        FractalClock.Reset();
    }

    /// <summary>Registers a custom per-frame ticker driven by the same heartbeat as animations: <paramref name="advance"/>
    /// is called each frame with the frame delta and returns true when it's done (then it's dropped). Used for
    /// physics-style updates that aren't a property animation - e.g. scroll inertia.</summary>
    public void AddTicker(Func<double, bool> advance) => Add(new DelegateTicker(advance, false));

    /// <summary>Registers a ticker that runs until something else ends it (a caret blinking while focused, playback that
    /// loops) rather than settling by itself: the application counts as idle while it runs. <paramref name="advance"/>
    /// still returns true to stop. <paramref name="step"/>: how often it changes anything, in seconds - a caret's blink;
    /// 0 for every frame (<see cref="EndlessStep"/>).</summary>
    public void AddEndlessTicker(Func<double, bool> advance, double step = 0) =>
        Add(new DelegateTicker(advance, true, step));

    /// <summary>How often the endless tickers need a tick, in seconds, when nothing else runs: the shortest step one
    /// declared; 0 when one declared none - it changes every frame - or none runs. A loop that sleeps between frames - a
    /// universe drawing on demand - wakes this often for them, not every frame.</summary>
    public double EndlessStep
    {
        get
        {
            var step = double.MaxValue;
            foreach (var animation in _active)
            {
                if (!animation.IsEndless)
                {
                    continue;
                }

                var own = animation is DelegateTicker ticker ? ticker.Step : 0;
                if (own <= 0)
                {
                    return 0;
                }

                step = Math.Min(step, own);
            }

            return step == double.MaxValue ? 0 : step;
        }
    }

    /// <summary>True while an animation that finishes on its own is still running - a transition, a fade, inertia. Endless
    /// ones do not count.</summary>
    public bool IsSettling
    {
        get
        {
            foreach (var animation in _active)
            {
                if (!animation.IsEndless)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Advances every running animation by <paramref name="deltaSeconds"/>. Called once per frame.</summary>
    public void Tick(double deltaSeconds)
    {
        _ticks++;

        // Re-publish what the render thread composes its matrices FROM (the element's base transform, where layout put it,
        // what size it is). Only the loop thread may read the live tree, and only it can change any of this - so while it is
        // stalled the render thread's copy cannot go stale: no loop, no layout.
        Compositor.RefreshBases();

        if (_active.Count == 0) return;

        // Advance a SNAPSHOT: a finishing animation's completion callback may start OR cancel animations (e.g. a tab
        // drag settling then committing the reorder + clearing transforms), which mutates _active. Iterating _active
        // directly would corrupt the loop (skip/re-advance/out-of-range). A finished animation is removed via Remove
        // (a no-op if a callback already canceled it); animations started during a callback are advanced next tick.
        _tickBuffer.Clear();
        _tickBuffer.AddRange(_active);
        foreach (var animation in _tickBuffer)
        {
            // An earlier animation's completion callback may have CANCELED this one (removed it from _active). Don't
            // advance a canceled animation: its Advance would re-write the Animation-priority value the cancel just
            // cleared, and - being gone from _active - nothing would clear it again (a stuck offset). O(1) via the set
            // mirror: this ran on EVERY animation of every frame, so a linear scan made the tick quadratic.
            if (!_activeSet.Contains(animation)) continue;
            // Safety net: mark the animation's target per component, never a global flag, which would disable partial
            // renders. Delegate tickers have no target.
            if (animation.DirtyTarget is { } dirtyTarget && animation is not RunningKeyFrameAnimation { IsComposited: true })
            {
                RenderDirty.MarkGeometry(dirtyTarget);
            }
            if (Advance(animation, deltaSeconds))
                Remove(animation);
        }
    }

    // One that throws is stopped, with what it composites, and its error logged; the others go on. Kept on, it would throw
    // again on every tick and stop each frame there.
    private static bool Advance(IRunningAnimation animation, double deltaSeconds)
    {
        try
        {
            return animation.Advance(deltaSeconds);
        }
        catch (Exception fault)
        {
            (animation as RunningKeyFrameAnimation)?.ReleaseComposited();
            Serilog.Log.Logger.Error(fault, "An animation or ticker threw and was stopped: {Animation}", animation);
            return true;
        }
    }

    // Elements outside the live tree (parked, or still being built, maybe off-thread) do not animate.
    private static bool CanAnimate(AdamantiumComponent target)
        => target is not IUIComponent visual || (visual.IsAttachedToVisualTree && !visual.IsParked);

    // A target that is not a visual (a Transform, a gradient stop) has no attachment of its own, so it can only be judged
    // by the element that owns it - see DeferIfOutOfTree.

    // Starts requested while out of the tree, run when the element goes up (a trigger's enter action fires only once);
    // weak keys. What an element asked for before it is in any instance: no instance's to keep.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AdamantiumComponent, List<Action>> Deferred = new();

    private static void Defer(AdamantiumComponent target, Action start)
    {
        var pending = Deferred.GetValue(target, static _ => new List<Action>());
        lock (pending) pending.Add(start);
    }

    /// <summary>If the target is out of the live tree, keeps <paramref name="start"/> until <paramref name="wakeOn"/> (the
    /// owning element, for non-visual targets) goes up, and returns true.</summary>
    public static bool DeferIfOutOfTree(AdamantiumComponent target, AdamantiumComponent wakeOn, Action start)
    {
        if (target == null) return false;
        if (CanAnimate(target) && CanAnimate(wakeOn)) return false;

        Defer(wakeOn ?? target, start);
        return true;
    }

    /// <summary>Keeps <paramref name="start"/> until <paramref name="target"/> - held by no element yet, so in no instance -
    /// is taken: given a parent to inherit from, or painted with.</summary>
    internal static void DeferUntilHeld(AdamantiumComponent target, Action start)
    {
        target.WaitsToAnimate = true;
        Defer(target, start);
    }

    /// <summary>Runs what was asked for while <paramref name="target"/> was outside the tree, or held by nothing. Called as
    /// it attaches, or is taken.</summary>
    public static void StartDeferred(AdamantiumComponent target)
    {
        if (target == null || !Deferred.TryGetValue(target, out var pending)) return;

        Action[] starts;
        lock (pending)
        {
            if (pending.Count == 0) return;
            starts = pending.ToArray();
            pending.Clear();
        }

        Deferred.Remove(target);
        target.WaitsToAnimate = false;
        foreach (var start in starts) start();
    }

    internal void Begin(AdamantiumComponent target, AdamantiumProperty property, PropertyAnimation animation, Action completed,
        double resumeElapsed = 0)
    {
        // Re-animating the same property restarts from the new animation - drop the in-flight one once this one has taken
        // its place on the render thread.
        IRunningAnimation running = animation.Curve(property) is { } curve
            ? new RunningKeyFrameAnimation(Compositor, target, curve, animation.FillBehavior, false, completed, resumeElapsed,
                animation)
            : new RunningAnimation(target, property, animation, completed, resumeElapsed);
        RemoveWhere(a => a.Animates(target, property));
        if (!running.Advance(0))   // apply the From value immediately so there is no one-frame flash before the first tick
        {
            Add(running);
        }
    }

    /// <summary>Starts a keyframe <see cref="Animation"/> on <paramref name="target"/>, dropping any in-flight animation
    /// that drives one of the same properties.</summary>
    internal void BeginKeyFrame(AdamantiumComponent target, Animation animation, Action completed, double resumeElapsed = 0)
    {
        var running = new RunningKeyFrameAnimation(Compositor, target, animation, completed, resumeElapsed);
        foreach (var property in running.Properties)
            RemoveWhere(a => a.Animates(target, property));
        if (!running.Advance(0))   // apply the start values immediately so there is no one-frame flash
        {
            Add(running);
        }
    }

    /// <summary>The elapsed time of the animation currently running on <paramref name="target"/> (any property), or null if
    /// none - so a re-templated trigger can hand the phase to its successor (see RunAnimationAction). Loop thread.</summary>
    internal double? GetElapsed(AdamantiumComponent target)
    {
        foreach (var a in _active)
        {
            if (a is RunningKeyFrameAnimation rk && rk.AnimatesTarget(target))
            {
                return rk.CurrentElapsed;
            }

            if (a is RunningAnimation ra && ra.AnimatesTarget(target))
            {
                return ra.CurrentElapsed;
            }
        }

        return null;
    }

    /// <summary>The elapsed time of <paramref name="animation"/> running on <paramref name="target"/>, or null if it is not
    /// running there. Loop thread.</summary>
    internal double? ElapsedOf(Timeline animation, AdamantiumComponent target)
    {
        foreach (var a in _active)
        {
            if (a is RunningKeyFrameAnimation rk && ReferenceEquals(rk.Source, animation) && rk.AnimatesTarget(target))
            {
                return rk.CurrentElapsed;
            }

            if (a is RunningAnimation ra && ReferenceEquals(ra.Source, animation) && ra.AnimatesTarget(target))
            {
                return ra.CurrentElapsed;
            }
        }

        return null;
    }

    /// <summary>Stops the animation (if any) running on <paramref name="property"/> of <paramref name="target"/> without
    /// firing its completion callback. Returns true if one was running. The caller releases the held animation value.</summary>
    internal bool Cancel(AdamantiumComponent target, AdamantiumProperty property) =>
        RemoveWhere(a => a.Animates(target, property)) > 0;

    /// <summary>Stops EVERY animation running on <paramref name="target"/> (any property), without firing completions -
    /// the WPF <c>StopStoryboard</c> analog. Used to end a looping animation on demand (e.g. a StopAnimationAction, or a
    /// recycled loading card whose pulse must stop once its real item has loaded). The held Animation-priority values
    /// stay until the caller/property system releases them.</summary>
    public void Cancel(AdamantiumComponent target) => RemoveWhere(a => a.AnimatesTarget(target));

    /// <summary>Stops everything running anywhere under <paramref name="root"/> - what parking a whole page needs. ONE
    /// pass over what is actually running, asking each animation whether its target sits in that subtree: a page has a
    /// thousand realized rows and hardly any of them animate, so asking every ROW instead cost a scan of the running list
    /// per row and dwarfed the work it was meant to save.</summary>
    public void CancelSubtree(IUIComponent root)
    {
        if (root == null) return;

        RemoveWhere(a => a.DirtyTarget is { } target && IsWithin(target, root));
    }

    private static bool IsWithin(IUIComponent node, IUIComponent root)
    {
        for (var current = node; current != null; current = current.VisualParent)
        {
            if (ReferenceEquals(current, root)) return true;
        }

        return false;
    }

    /// <summary>Records that <paramref name="holder"/> wants an animation running on <paramref name="target"/>.</summary>
    public void Retain(AdamantiumComponent target, object holder)
    {
        if (target == null || holder == null) return;
        if (!_holders.TryGetValue(target, out var holders))
            _holders[target] = holders = new HashSet<object>();
        holders.Add(holder);
    }

    /// <summary>Releases <paramref name="holder"/>'s claim on <paramref name="target"/> and stops the target's animations
    /// once nobody holds it any more. A release with no recorded holder still cancels (a Stop that was never preceded by
    /// a Run behaves exactly as <see cref="Cancel(AdamantiumComponent)"/>).</summary>
    public void Release(AdamantiumComponent target, object holder)
    {
        if (target == null) return;
        if (_holders.TryGetValue(target, out var holders) && holder != null)
        {
            holders.Remove(holder);
            if (holders.Count > 0) return;   // another host still wants it - keep it running
            _holders.Remove(target);
        }
        Cancel(target);
    }

    // Wraps a delegate as a running "animation" so a non-property per-frame updater (scroll inertia) rides the heartbeat.
    private sealed class DelegateTicker : IRunningAnimation
    {
        private readonly Func<double, bool> _advance;

        public DelegateTicker(Func<double, bool> advance, bool isEndless, double step = 0)
        {
            _advance = advance;
            IsEndless = isEndless;
            Step = step;
        }

        /// <summary>How often it changes anything, in seconds; 0 for every frame.</summary>
        public double Step { get; }

        public bool Advance(double deltaSeconds) => _advance(deltaSeconds);
        public bool Animates(AdamantiumComponent target, AdamantiumProperty property) => false;
        public bool AnimatesTarget(AdamantiumComponent target) => false;
        public IUIComponent DirtyTarget => null;
        public bool IsEndless { get; }

        public override string ToString() => $"ticker {_advance.Method.DeclaringType?.FullName}.{_advance.Method.Name}";
    }
}
