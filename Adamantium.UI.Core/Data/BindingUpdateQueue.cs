using System.Collections.Generic;
using System.Threading;
using Adamantium.UI.Core.Diagnostics;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Core.Data;

/// <summary>A loop's bindings waiting to push their values: coalesced to one apply per binding per frame.
/// <see cref="Flush"/> runs before layout on the loop's thread and drains dependent chains; queueing is thread-safe.
/// </summary>
public sealed class BindingUpdateQueue
{
    private readonly IDispatcher _dispatcher;
    private readonly IUIContext _context;
    private readonly Lock _sync = new();
    private readonly HashSet<BindingExpressionBase> _dirty = new();
    private readonly List<BindingExpressionBase> _batch = new();   // reused snapshot buffer

    internal BindingUpdateQueue(IUIContext context)
    {
        _context = context;
        _dispatcher = context.Dispatcher;
    }

    /// <summary>F2 budget: the maximum number of binding updates applied per <see cref="Flush"/> (i.e. per frame).
    /// Default 10000 - high enough that a normal frame's handful of updates never hit it, low enough to bound a binding
    /// storm (anything over the cap stays dirty and drains over later frames). Set to 0 to disable (apply all each
    /// frame), or raise/lower it (e.g. 50000) to taste.</summary>
    public int MaxAppliesPerFlush { get; set; } = 10000;

    /// <summary>True when no binding waits to push its value - over-budget leftovers included.</summary>
    public bool IsEmpty
    {
        get
        {
            lock (_sync)
            {
                return _dirty.Count == 0;
            }
        }
    }

    /// <summary>Marks an expression for the next coalesced flush (deduped: enqueuing twice still applies once).</summary>
    internal void Enqueue(BindingExpressionBase expression)
    {
        // Waiting in another loop's queue - its target joined this instance meanwhile: one queue holds it, the last.
        if (expression.QueuedIn is { } previous && !ReferenceEquals(previous, this))
        {
            previous.Remove(expression);
        }

        lock (_sync)
        {
            _dirty.Add(expression);
            expression.QueuedIn = this;
        }

        _dispatcher.Request();   // a value is waiting to be pushed to its target - the loop owes a frame
    }

    /// <summary>Drops a (e.g. closed) expression so a dead binding is never applied.</summary>
    internal void Remove(BindingExpressionBase expression)
    {
        lock (_sync) _dirty.Remove(expression);
    }

    /// <summary>How many times a single <see cref="Flush"/> re-drains what its own applies dirtied. Deep enough for any
    /// real dependent chain, finite so a pair of bindings that never settle costs a few rounds a frame instead of hanging
    /// the loop - the leftovers drain over later frames, exactly as an over-budget batch does.</summary>
    private const int MaxCascadeRounds = 8;

    /// <summary>Applies every pending binding update (coalesced), including the ones those applies dirty in turn, so the
    /// graph is settled before layout reads it.</summary>
    public void Flush()
    {
        // The failures reported BEFORE this flush have had their frame to mend; what is still broken after it is broken.
        var suspects = BindingTrace.TakeSuspects(_dispatcher);

        // Drain the cascade now so layout never sees one of two dependent bindings stale; the budget spans all rounds.
        var remaining = MaxAppliesPerFlush > 0 ? MaxAppliesPerFlush : int.MaxValue;
        for (var round = 0; round < MaxCascadeRounds && remaining > 0; round++)
        {
            var applied = FlushOnce(remaining);
            if (applied == 0)
            {
                break;
            }

            remaining -= applied;
        }

        BindingTrace.Confirm(suspects);
    }

    /// <summary>One coalesced pass over the currently-dirty expressions; returns how many were applied.</summary>
    private int FlushOnce(int budget)
    {
        lock (_sync)
        {
            if (_dirty.Count == 0) return 0;
            _batch.Clear();
            if (_dirty.Count > budget)
            {
                // Over budget: apply only the first N this flush; the rest stay dirty and drain over later frames.
                foreach (var expression in _dirty)
                {
                    _batch.Add(expression);
                    if (_batch.Count >= budget) break;
                }
                foreach (var expression in _batch)
                    _dirty.Remove(expression);
            }
            else
            {
                _batch.AddRange(_dirty);
                _dirty.Clear();
            }
        }
        // Apply OUTSIDE the lock: ApplyPending runs converters + SetValue and can re-enter Enqueue (dependent bindings),
        // which would deadlock under the lock; those re-enqueues land in _dirty for the next round.
        var count = _batch.Count;
        foreach (var expression in _batch)
        {
            // A target that joined another context's tree meanwhile is that context's to write.
            if (expression.TargetContext is { } context && !ReferenceEquals(context.Bindings, this))
            {
                context.Bindings.Enqueue(expression);
                continue;
            }

            expression.ApplyPending();   // diagnostics counted in UpdateTarget (the actual target write), not here
        }
        _batch.Clear();
        return count;
    }
}
