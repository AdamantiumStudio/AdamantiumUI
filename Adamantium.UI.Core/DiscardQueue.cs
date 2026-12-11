using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Core;

/// <summary>A loop's discarded elements, released in batches between its frames on its own thread, so what is keyed by
/// them can let go. Deferred so teardown stays cheap and elements that came back meanwhile are skipped.</summary>
public sealed class DiscardQueue
{
    private readonly IDispatcher _dispatcher;
    private readonly IUIContext _context;

    // Waiting to be released. Elements only - what holds them is asked at drain time, not now.
    private readonly Queue<FundamentalUIComponent> _pending = new();

    // Reused across drains: the batch handed to what lets go.
    private readonly List<IFundamentalUIComponent> _batch = new();

    private long _releasedBatches;
    private long _discards;

    internal DiscardQueue(IUIContext context)
    {
        _context = context;
        _dispatcher = context.Dispatcher;
    }

    /// <summary>Raised from the drain once per released batch, on the loop's thread, after the loop's own animations,
    /// layout and parked views have let go. Handlers must not throw; the batch is a span so it cannot be kept.</summary>
    public event DiscardedVisuals.DiscardedHandler Released;

    /// <summary>How many are still waiting. Zero means the last teardown has been fully paid for.</summary>
    public int PendingCount
    {
        get
        {
            lock (_pending) return _pending.Count;
        }
    }

    /// <summary>Counts the batches released so far, so a reader holding visuals in a map of its own can tell, by one
    /// comparison, that some of them may have died since it last looked.</summary>
    public long ReleasedBatches => Interlocked.Read(ref _releasedBatches);

    /// <summary>Counts the elements discarded so far.</summary>
    public long Discards => Interlocked.Read(ref _discards);

    internal long NextDiscard() => Interlocked.Increment(ref _discards);

    /// <summary>Called by <see cref="FundamentalUIComponent.MarkDiscarded"/> - the O(1) half of a teardown.</summary>
    internal void Enqueue(FundamentalUIComponent gone)
    {
        lock (_pending) _pending.Enqueue(gone);
    }

    /// <summary>Releases up to <paramref name="budget"/> queued elements, skipping any that came back, and returns how
    /// many were released.</summary>
    public int Drain(int budget)
    {
        if (budget <= 0) return 0;

        _batch.Clear();
        lock (_pending)
        {
            while (_batch.Count < budget && _pending.Count > 0)
            {
                var candidate = _pending.Dequeue();
                if (candidate.Lifecycle == VisualLifecycle.Discarded) _batch.Add(candidate);
            }
        }

        if (_batch.Count == 0) return 0;

        var released = Release(CollectionsMarshal.AsSpan(_batch), ReleasedBatches + 1);
        Interlocked.Increment(ref _releasedBatches);
        _batch.Clear();
        return released;
    }

    /// <summary>Releases everything waiting: for a surface that draws no frames of its own to release between - the
    /// designer, a headless build, a test.</summary>
    public void DrainAll()
    {
        while (Drain(int.MaxValue) > 0)
        {
        }
    }

    // The elements' own release first (their bindings and behaviors), then what is keyed by them: the loop's own, then
    // whoever listens. In that order because a sweep may read the element, and an element that has let go of its bindings
    // is still a valid thing to read - whereas the reverse would have subsystems answering about an element whose sources
    // are still live.
    private int Release(ReadOnlySpan<IFundamentalUIComponent> gone, long batch)
    {
        foreach (var component in gone)
        {
            ((FundamentalUIComponent)component).ReleaseFromQueue(batch);
        }

        _context.Animations.StopReleasedOf(gone);
        LayoutManager.Forget(_context, gone);
        _context.Parked.ReleaseOwnedByReleased(gone);
        Released?.Invoke(gone);
        DiscardedVisuals.Raise(gone);
        return gone.Length;
    }
}
