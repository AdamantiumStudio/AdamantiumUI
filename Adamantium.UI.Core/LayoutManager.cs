using System;
using System.Collections.Generic;
using System.Threading;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Diagnostics;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Core;

/// <summary>Runs style, measure and arrange for one visual root, draining only nodes in its dirty queues. A node finds its
/// manager through <see cref="For"/>.</summary>
public sealed class LayoutManager
{
    // Backstop against a node that re-dirties itself every time it is laid out: bail the drain loop after this many iterations.
    private const int MaxPassIterations = 100;

    // No per-frame TIME budget: a pass always drains FULLY, so the drawn frame is internally consistent. An earlier budget
    // that cut a pass mid-way and re-queued the tail published TORN frames (a grid with tiles of two sizes). What replaced it:
    // the compositor presents at its own pace, and heavy INTAKE is bounded at the source (a virtualizing panel realizes only
    // viewport+margin, slicing big realizes over frames via InvalidateMeasureNextPass).

    private readonly IUIComponent _root;

    // Built on demand: For() creates a manager per parentless template element, and most of those are never used.
    private DirtyQueue _toReadLanguage;
    private DirtyQueue _toStyle;
    private DirtyQueue _toMeasure;
    private DirtyQueue _toArrange;
    // Nodes asking to be re-measured NEXT pass, not this one (a virtualizing panel slicing a large realize over frames).
    // Enqueuing into ToMeasure would drain it THIS pass - the very burst we spread. Promoted at the start of each pass.
    private HashSet<IUIComponent> _toMeasureNextPass;
    private List<IUIComponent> _passBuffer;      // reused snapshot buffer for one phase's drain
    private List<IUIComponent> _promoteBuffer;   // reused scratch for promoting next-pass deferrals
    private System.Diagnostics.Stopwatch _passStopwatch;   // reused per pass (RuntimeStats)

    private DirtyQueue ToReadLanguage => _toReadLanguage ??= new DirtyQueue();
    private DirtyQueue ToStyle => _toStyle ??= new DirtyQueue();
    private DirtyQueue ToMeasure => _toMeasure ??= new DirtyQueue();
    private DirtyQueue ToArrange => _toArrange ??= new DirtyQueue();
    private HashSet<IUIComponent> ToMeasureNextPass => _toMeasureNextPass ??= new HashSet<IUIComponent>();
    private List<IUIComponent> PassBuffer => _passBuffer ??= new List<IUIComponent>();
    private List<IUIComponent> PromoteBuffer => _promoteBuffer ??= new List<IUIComponent>();
    private System.Diagnostics.Stopwatch PassStopwatch => _passStopwatch ??= new System.Diagnostics.Stopwatch();

    public LayoutManager(IUIComponent root)
    {
        _root = root ?? throw new ArgumentNullException(nameof(root));
    }

    /// <summary>Forgets the managers of the roots among <paramref name="gone"/>, released from <paramref name="context"/>'s
    /// queue: nothing lays them out again, and what they queued would hold their nodes.</summary>
    internal static void Forget(IUIContext context, ReadOnlySpan<IFundamentalUIComponent> gone)
    {
        foreach (var component in gone)
        {
            if (component is IUIComponent root && context.LayoutManagers.TryGetValue(root, out var manager))
            {
                context.LayoutManagers.Remove(root);
                manager.Clear();
            }

            if (component is FundamentalUIComponent element) ForgetDetached(element);
        }
    }

    /// <summary>Forgets the manager <paramref name="element"/> keeps as a root in no instance.</summary>
    internal static void ForgetDetached(FundamentalUIComponent element)
    {
        Interlocked.Exchange(ref element.DetachedLayout, null)?.Clear();
    }

    /// <summary>Files the manager <paramref name="element"/> had while in no context with <paramref name="context"/>, the
    /// one it joined: a root still, it is laid out on that context's loop from now on.</summary>
    internal static void Adopt(FundamentalUIComponent element, IUIContext context)
    {
        if (Interlocked.Exchange(ref element.DetachedLayout, null) is not { } manager || element is not IUIComponent root)
        {
            return;
        }

        context.LayoutManagers.AddOrUpdate(root, manager);
    }

    private void Clear()
    {
        _toReadLanguage?.Clear();
        _toStyle?.Clear();
        _toMeasure?.Clear();
        _toArrange?.Clear();
        _toMeasureNextPass?.Clear();
        _deferred?.Clear();
    }

    // The manager of root - from its instance's loop; a root in no instance yet, a subtree being built, keeps its own
    // until it joins one.
    private static LayoutManager Find(IUIComponent root)
    {
        if (root.UIContext is { } context)
        {
            return context.LayoutManagers.TryGetValue(root, out var manager) ? manager : null;
        }

        return (root as FundamentalUIComponent)?.DetachedLayout;
    }

    /// <summary>Gets (creating once) the manager that owns the given root (a window at runtime, a subtree root in tests).</summary>
    public static LayoutManager GetOrCreate(IUIComponent root)
    {
        if (root.UIContext is { } context)
        {
            return context.LayoutManagers.GetValue(root, static r => new LayoutManager(r));
        }

        // In no instance yet: the root keeps its manager itself, and hands it to its loop once it joins one.
        if (root is not FundamentalUIComponent element)
        {
            return new LayoutManager(root);
        }

        if (Volatile.Read(ref element.DetachedLayout) is { } detached)
        {
            return detached;
        }

        var made = new LayoutManager(root);
        var held = Interlocked.CompareExchange(ref element.DetachedLayout, made, null) ?? made;

        // Joined an instance meanwhile, on its loop: the adopt there may have run before this was stored.
        if (root.UIContext is { } joined) Adopt(element, joined);
        return held;
    }

    /// <summary>What this manager's queues are holding - what is still to do before its root has settled.</summary>
    public (int Style, int Language, int Measure, int Arrange, int NextPass, int Deferred) QueuedCounts()
        => (_toStyle?.Count ?? 0, _toReadLanguage?.Count ?? 0, _toMeasure?.Count ?? 0, _toArrange?.Count ?? 0,
            _toMeasureNextPass?.Count ?? 0,
            _deferred?.Count ?? 0);

    /// <summary>Hands what waits in the manager of <paramref name="formerRoot"/> - a subtree built off the tree, now given
    /// a parent - to the managers its nodes belong to from now on, and forgets that manager. No pass ever runs on a root
    /// that has joined another tree, so what it queued would wait there, and be held, for as long as the root lives.</summary>
    public static void HandOver(IUIComponent formerRoot)
    {
        if (Find(formerRoot) is not { } manager)
        {
            return;
        }

        if (formerRoot.UIContext is { } context) context.LayoutManagers.Remove(formerRoot);
        else if (formerRoot is FundamentalUIComponent element) Interlocked.CompareExchange(ref element.DetachedLayout, null, manager);
        Move(manager._toReadLanguage, static node => For(node).InvalidateLanguage(node));
        Move(manager._toStyle, static node => For(node).InvalidateStyle(node));
        Move(manager._toMeasure, static node => For(node).InvalidateMeasure(node));
        Move(manager._toArrange, static node => For(node).InvalidateArrange(node));
        manager.TakeInDeferred();
        if (manager._toMeasureNextPass is not { Count: > 0 } nextPass)
        {
            return;
        }

        var nodes = new List<IUIComponent>(nextPass);
        nextPass.Clear();
        foreach (var node in nodes)
        {
            if (node is not FundamentalUIComponent { IsDiscarded: true })
            {
                For(node).InvalidateMeasureNextPass(node);
            }
        }
    }

    private static void Move(DirtyQueue queue, Action<IUIComponent> invalidate)
    {
        if (queue == null || queue.IsEmpty)
        {
            return;
        }

        var nodes = new List<IUIComponent>(queue.Count);
        queue.DrainInto(nodes);
        foreach (var node in nodes)
        {
            if (node is not FundamentalUIComponent { IsDiscarded: true })
            {
                invalidate(node);
            }
        }
    }

    /// <summary>Resolves the manager responsible for <paramref name="node"/> via its top-most visual ancestor.</summary>
    public static LayoutManager For(IUIComponent node)
    {
        // Overlay content resolves to its layout owner's manager. Otherwise read the cached RootVisual, or walk to the
        // local top when detached.
        if (node.LayoutRoot is { } owner)
        {
            return GetOrCreate(owner);
        }

        var root = node.RootVisual;
        if (root != null)
        {
            return GetOrCreate(root);
        }

        var top = node;
        while (top.VisualParent != null)
        {
            top = top.VisualParent;
        }
        return GetOrCreate(top);
    }

    // Every invalidation owes the loop another pass, so wake it: layout is NOT covered by render-dirty marks, so without
    // this the loop only woke on its 250 ms safety timeout and a tab's content crawled in at ~4 passes/sec.
    public void InvalidateStyle(IUIComponent node)
    {
        Dispatcher?.Request();
        if (OffPassThread) { Defer(DeferredKind.Style, node); return; }
        ToStyle.Enqueue(node);
    }

    /// <summary>Has <paramref name="node"/> read the application language again on the next pass.</summary>
    public void InvalidateLanguage(IUIComponent node)
    {
        Dispatcher?.Request();
        if (OffPassThread) { Defer(DeferredKind.Language, node); return; }
        ToReadLanguage.Enqueue(node);
    }

    /// <summary>How many times the measure queue ran dry: nothing waits to be measured from before the last time.</summary>
    internal int MeasureQueueRanDry { get; private set; }

    public void InvalidateMeasure(IUIComponent node)
    {
        Dispatcher?.Request();
        if (OffPassThread) { Defer(DeferredKind.Measure, node); return; }
        // A measure-invalid node also needs re-arranging: enqueue both so arrange re-runs after measure recomputes sizes.
        ToMeasure.Enqueue(node);
        ToArrange.Enqueue(node);
    }

    public void InvalidateArrange(IUIComponent node)
    {
        Dispatcher?.Request();
        if (OffPassThread) { Defer(DeferredKind.Arrange, node); return; }
        ToArrange.Enqueue(node);
    }

    // The loop of the root's instance, woken by every invalidation. None for a root in no instance's tree.
    private IDispatcher Dispatcher => _root.Dispatcher;

    // The thread that ran this root's last pass: it owns these queues. Only theirs - the loop's own thread is the loop's.
    private volatile int _passThreadId;

    // True off the pass thread: deferred tab builds on a worker can reach these non-thread-safe queues.
    private bool OffPassThread => _passThreadId != 0 && Environment.CurrentManagedThreadId != _passThreadId;

    // What an invalidation from another thread asked for, saved for the next pass on the root's own thread.
    private enum DeferredKind
    {
        Language,
        Style,
        Measure,
        Arrange,
    }

    private readonly record struct DeferredInvalidation(DeferredKind Kind, IUIComponent Node);

    // Made by the first invalidation from another thread: most roots never see one.
    private System.Collections.Concurrent.ConcurrentQueue<DeferredInvalidation> _deferred;

    private void Defer(DeferredKind kind, IUIComponent node)
    {
        if (_deferred == null)
        {
            System.Threading.Interlocked.CompareExchange(ref _deferred,
                new System.Collections.Concurrent.ConcurrentQueue<DeferredInvalidation>(), null);
        }

        _deferred.Enqueue(new DeferredInvalidation(kind, node));
    }

    // What other threads invalidated since the last pass, on the root's own thread now - through whichever manager each
    // node belongs to by now.
    private void TakeInDeferred()
    {
        if (_deferred == null)
        {
            return;
        }

        while (_deferred.TryDequeue(out var deferred))
        {
            var node = deferred.Node;
            var manager = For(node);
            switch (deferred.Kind)
            {
                case DeferredKind.Language: manager.InvalidateLanguage(node); break;
                case DeferredKind.Style: manager.InvalidateStyle(node); break;
                case DeferredKind.Measure: manager.InvalidateMeasure(node); break;
                default: manager.InvalidateArrange(node); break;
            }
        }
    }

    /// <summary>Requests <paramref name="node"/> be re-measured on the NEXT pass, not this one - a virtualizing panel
    /// continuing a sliced realize. Safe mid-pass: it doesn't touch this pass's queues.</summary>
    // Nothing else will wake the loop for this (the work is already known), so signal here or the fill stalls until the timeout.
    public void InvalidateMeasureNextPass(IUIComponent node)
    {
        ToMeasureNextPass.Add(node);
        Dispatcher?.Request();
    }

    /// <summary>Raised at the end of a pass that actually did work (queues drained) - layout settled for this frame. Not
    /// raised on a clean frame, so a consumer (e.g. the render cache) can rebuild on this instead of every frame.</summary>
    public event EventHandler LayoutUpdated;

    // After a pass that settled, and after the layer laid an overlay of this manager out: what lays out by where it
    // stands checks its place, the elements above it now arranged.
    internal event EventHandler PlacesSettled;

    internal void OverlayArranged() => PlacesSettled?.Invoke(this, EventArgs.Empty);

    /// <summary>True when this root owes no layout work at all (nothing queued, nothing deferred to the next pass).</summary>
    public bool IsSettled => ToStyle.IsEmpty && ToReadLanguage.IsEmpty && ToMeasure.IsEmpty && ToArrange.IsEmpty && ToMeasureNextPass.Count == 0;

    /// <summary>
    /// Runs one layout pass: drain style (themes can change templates, so it precedes measure), then measure, then arrange,
    /// ancestors-first within each. Re-dirtying during the pass loops until all queues drain.
    /// </summary>
    public void ExecuteLayoutPass() => ExecuteLayoutPass(isRecording: false);

    /// <summary>A pass run while the window's frame is being recorded - an adorner laid out by the stage that draws it.
    /// The bindings waiting are left for the next frame's pass: the queue is the loop's, for all its windows, and what
    /// they would move now is marked after its window recorded, and lost when the frame's marks are cleared. For the same
    /// reason nobody is told that the layout settled: a theme change ended here left its busy overlay drawn.</summary>
    public void ExecuteLayoutPassWhileRecording() => ExecuteLayoutPass(isRecording: true);

    private void ExecuteLayoutPass(bool isRecording)
    {
        // WHO owns these queues: whoever runs the pass. Stamped here rather than configured, because that is the one
        // place the answer is a fact. Everything off this thread routes aside - see InvalidateMeasure.
        _passThreadId = Environment.CurrentManagedThreadId;

        // ...and take in whatever arrived from another thread since the last pass.
        TakeInDeferred();

        // Apply this frame's batched (coalesced) binding updates BEFORE laying out, so their target writes and the
        // invalidations they trigger drain in this same pass. The queue is the loop's: its first root's pass empties it.
        if (!isRecording)
        {
            _root.UIContext?.Bindings.Flush();
        }

        // Promote nodes that deferred to this pass. Snapshot+clear first: a promoted node may re-defer for the NEXT pass,
        // which must land in the now-empty set. InvalidateMeasure (not a bare enqueue) so the validity flag is cleared.
        if (ToMeasureNextPass.Count > 0)
        {
            PromoteBuffer.Clear();
            foreach (var node in ToMeasureNextPass) PromoteBuffer.Add(node);   // struct enumerator, no alloc
            ToMeasureNextPass.Clear();
            foreach (var node in PromoteBuffer)
                if (node is IMeasurableComponent measurable) measurable.InvalidateMeasure();
            PromoteBuffer.Clear();
        }

        // Forward-progress safety net: if the root is dirty but was never enqueued (invalidated during construction, before
        // this manager existed), seed it now. O(1) - two flag reads - so a clean frame still costs nothing.
        if (_root is IMeasurableComponent rootMeasurable)
        {
            if (!rootMeasurable.IsMeasureValid) InvalidateMeasure(_root);
            else if (!rootMeasurable.IsArrangeValid) ToArrange.Enqueue(_root);
        }

        PassStopwatch.Restart();   // time the pass for RuntimeStats

        var didWork = false;
        var iterations = 0;
        while (!ToStyle.IsEmpty || !ToReadLanguage.IsEmpty || !ToMeasure.IsEmpty || !ToArrange.IsEmpty)
        {
            if (++iterations > MaxPassIterations)
            {
                if (LayoutTrace.Enabled) LayoutTrace.Log($"LAYOUT PASS aborted after {MaxPassIterations} iterations (re-dirty loop)");
                break;
            }
            didWork = true;

            // Drain snapshots in style, language, measure, arrange order; work re-dirtied meanwhile waits for the next
            // iteration. The language is read on the parts the theme gave, and what it writes is measured.
            DrainPhase(ToStyle, ApplyTheme);
            DrainPhase(ToReadLanguage, ReadLanguage);
            DrainPhase(ToMeasure, MeasureDirty);
            if (ToMeasure.IsEmpty) MeasureQueueRanDry++;
            DrainPhase(ToArrange, ArrangeDirty);
        }

        var settled = ToStyle.IsEmpty && ToReadLanguage.IsEmpty && ToMeasure.IsEmpty && ToArrange.IsEmpty;

        // A pass that found NOTHING to do is the "swap has settled" signal for RenderDirty.ForceStructuralUntilSettled
        // (theme/DPI): every settle write flows through this pass, so a workless pass means the cascade is done. Unlike
        // LayoutUpdated (a pass that did work, one of a cascade's several), only a workless pass proves nothing is left;
        // it is told on the root's loop, to whoever started the cascade there.
        if (!didWork && !isRecording)
        {
            _root.UIContext?.RenderMarks.NotifyLayoutSettled();
            _root.UIContext?.NotifyLayoutSettled(this);
        }

        RuntimeStats.LastLayoutPassMs = PassStopwatch.Elapsed.TotalMilliseconds;

        if (didWork) Diagnostics.LayoutTrace.Count(typeof(LayoutManager), "*pass*");
        RuntimeStats.LastPassBudgetDeferred = !settled;

        // LayoutUpdated = "layout settled this frame" - only when everything drained.
        if (didWork && settled)
        {
            LayoutUpdated?.Invoke(this, EventArgs.Empty);
            PlacesSettled?.Invoke(this, EventArgs.Empty);
        }

        // Coalesced resource-change notification: the style drain may have loaded a new theme's dictionaries, so fire
        // ResourcesChanged once, here, after they're present. No-op (a flag read) when nothing changed.
        _root.UIContext?.ResourceManager?.FlushResourceChanges();
    }

    internal static bool HasCollapsedAncestor(IUIComponent node)
    {
        for (var parent = node.VisualParent; parent != null; parent = parent.VisualParent)
        {
            if (parent.Visibility == Visibility.Collapsed) return true;
        }

        return false;
    }

    internal void SettleOverlay()
    {
        for (var i = 0; i < MaxPassIterations && _toStyle is { IsEmpty: false }; i++)
            DrainPhase(ToStyle, ApplyTheme);

        if (_toMeasureNextPass is { Count: > 0 })
        {
            PromoteBuffer.Clear();
            foreach (var node in _toMeasureNextPass) PromoteBuffer.Add(node);
            _toMeasureNextPass.Clear();
            foreach (var node in PromoteBuffer)
                if (node is IMeasurableComponent measurable) measurable.InvalidateMeasure();
            PromoteBuffer.Clear();
        }

        _toMeasure?.Clear();
        _toArrange?.Clear();
        MeasureQueueRanDry++;
    }

    // Drains one queue FULLY as a snapshot (work re-dirtied during the phase waits for the next iteration), ancestors-first.
    private void DrainPhase(DirtyQueue queue, Action<IUIComponent> process)
    {
        queue.DrainInto(PassBuffer);
        for (var i = 0; i < PassBuffer.Count; i++)
            process(PassBuffer[i]);
        PassBuffer.Clear();
    }

    private static void ReadLanguage(IUIComponent node)
    {
        if (node is FundamentalUIComponent { IsDiscarded: false } element)
        {
            element.ReadLanguage();
        }
    }

    private static void ApplyTheme(IUIComponent node)
    {
        // Judging "is this worth theming" by tree membership was tried and REVERTED: it took the toolbar and the tab
        // strip out with the rest, because a node that merely MOVES from the old template into the new one is out of
        // the tree at the moment the queue is drained and is not dead at all. The teardown says so instead.
        if (node is FundamentalUIComponent { IsDiscarded: true })
        {
            return;
        }

        if (node is FundamentalUIComponent { IsStyleApplied: false } themed)
        {
            themed.ApplyCurrentTheme();
        }
    }

    private static void MeasureDirty(IUIComponent node)
    {
        var control = (IMeasurableComponent)node;
        if (control.IsMeasureValid) return;   // already measured this pass via an ancestor's cascade

        // A part of a removed template measured here took the content its successor was showing.
        if (node is FundamentalUIComponent { IsDiscarded: true }) return;

        if (HasCollapsedAncestor(node))
        {
            control.InvalidateMeasure();
            return;
        }

        if (LayoutTrace.Enabled)
        {
            var name = string.IsNullOrEmpty(node.Name) ? node.GetType().Name : node.Name;
            LayoutTrace.Log($"MEASURE-DIRTY {name}");
        }

        var before = control.DesiredSize;

        // Re-measure with the element's OWN cached constraint, NOT a guess; MeasureOverride cascades down, the validity gate
        // skipping any clean subtree. A root visual uses its client size; a never-measured top uses its Width/Height.
        if (node is IRootVisualComponent root)
        {
            MeasureControl(control, root.ClientWidth, root.ClientHeight);
        }
        else if (control.PreviousMeasureConstraint is { } cached)
        {
            control.Measure(cached);
        }
        else
        {
            MeasureControl(control, control.Width, control.Height);
        }

        // Propagate up only if the child's OUTWARD size changed (else the re-measure stayed contained). EXCEPT a parent that
        // is a MEASURE BOUNDARY (fixed size, or a virtualizing host whose extent is count×cell): propagating in is spurious
        // and, running outside the panel's _inLayout mute, re-dirties it every iteration and spins to MaxPassIterations
        // (draining the whole realize backlog in one pass). Honor the boundary so InvalidateMeasureNextPass is respected.
        if (control.DesiredSize != before
            && node.VisualParent is IMeasurableComponent { IsMeasureValid: true } parent
            && !parent.IsMeasureBoundary)
        {
            parent.InvalidateMeasure();
        }
    }

    private void ArrangeDirty(IUIComponent node)
    {
        var control = (IMeasurableComponent)node;
        if (control.IsArrangeValid) return;

        if (node.Visibility == Visibility.Collapsed) return;

        if (HasCollapsedAncestor(node))
        {
            control.InvalidateArrange();
            return;
        }

        if (!control.IsMeasureValid)
        {
            if (ToMeasure.Contains(node))
            {
                ToArrange.Enqueue(node);
            }

            return;
        }

        // Arrange into the node's own last slot; a never-arranged node fills its measured area, and the root uses the live
        // client rect.
        var slot = node is IRootVisualComponent { ClientWidth: > 0, ClientHeight: > 0 } root
            ? new Rect(0, 0, root.ClientWidth, root.ClientHeight)
            : control.PreviousArrangeSlot ?? new Rect(control.DesiredSize);
        if (LayoutTrace.Enabled)
        {
            var name = string.IsNullOrEmpty(node.Name) ? node.GetType().Name : node.Name;
            LayoutTrace.Log($"ARRANGE-DIRTY {name}: -> Arrange({slot})");
        }
        control.Arrange(slot);
    }

    private static void MeasureControl(IMeasurableComponent control, Double width, Double height)
    {
        if (!Double.IsNaN(width) && !Double.IsNaN(height))
        {
            control.Measure(new Size<double>(width, height));
        }
        else if (Double.IsNaN(width) && !Double.IsNaN(height))
        {
            control.Measure(new Size<double>(Double.PositiveInfinity, height));
        }
        else if (!Double.IsNaN(width) && Double.IsNaN(height))
        {
            control.Measure(new Size<double>(width, Double.PositiveInfinity));
        }
        else
        {
            control.Measure(Size<double>.Infinity);
        }
    }

    /// <summary>
    /// A set of dirty nodes drained ancestors-first: dedup via a membership set, ordered by visual depth via a min-heap so a
    /// parent is processed before its children (their cascade validates them, so their own dequeue no-ops on the gate).
    /// Depth is computed at enqueue time; a stale order only costs redundant work, not correctness (the validity gates make
    /// re-processing safe).
    /// </summary>
    private sealed class DirtyQueue
    {
        private readonly PriorityQueue<IUIComponent, int> _heap = new();
        private readonly HashSet<IUIComponent> _members = new();

        public bool IsEmpty => _members.Count == 0;

        public bool Contains(IUIComponent node) => _members.Contains(node);

        internal int Count => _members.Count;

        public void Clear()
        {
            if (_members.Count == 0) return;
            _members.Clear();
            _heap.Clear();
        }

        public void Enqueue(IUIComponent node)
        {
            if (!_members.Add(node)) return;
            _heap.Enqueue(node, Depth(node));
        }

        /// <summary>Removes all currently-queued nodes into <paramref name="buffer"/> in ancestors-first (depth) order.
        /// Nodes enqueued AFTER this returns (re-dirtied during processing) stay queued for the next drain.</summary>
        public void DrainInto(List<IUIComponent> buffer)
        {
            buffer.Clear();
            while (_heap.Count > 0)
            {
                var node = _heap.Dequeue();
                if (_members.Remove(node))
                {
                    buffer.Add(node);
                }
            }
        }

        private static int Depth(IUIComponent node)
        {
            var depth = 0;
            var parent = node.VisualParent;
            while (parent != null)
            {
                depth++;
                parent = parent.VisualParent;
            }
            return depth;
        }
    }
}
