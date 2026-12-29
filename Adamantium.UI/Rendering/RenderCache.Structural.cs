using System.Collections.Generic;
using System.Linq;
using Adamantium.UI.Core;

namespace Adamantium.UI.Rendering;

public partial class RenderCache
{
    private bool _needRenumber;   // PlanNewChildren ran out of rank space -> renumber (a cheap order-walk), not a full-walk fallback
    private readonly HashSet<IUIComponent> _rankedBeforeRenumber = new();

    private readonly List<int> _prevVisible = new();   // BuildNeighborMaps: nearest painted sibling before i
    private readonly List<int> _nextAnchor = new();    // BuildNeighborMaps: nearest ranked, not-being-placed sibling after i

    private readonly List<(IUIComponent Component, long Rank)> _plannedList = new();
    private readonly HashSet<IUIComponent> _plannedSet = new();
    private readonly List<IUIComponent> _removedList = new();    // DETACHED: free the units
    private readonly List<IUIComponent> _undrawnList = new();    // HIDDEN: keep the units, just stop drawing
    private readonly HashSet<IUIComponent> _removedSet = new();  // either fate - "left the paint order"

    private readonly List<IUIComponent> _childBuf2 = new();      // TryLastRankOfSubtree / SuccessorRank (never nest with _childBuf)
    private readonly List<IUIComponent> _localChildBuf = new();  // CollectSubtreeInPaintOrder scratch
    private readonly HashSet<IUIComponent> _plannedHidden = new();   // planned, but hidden: ranked, drawing nothing
    private readonly Stack<(IUIComponent Component, bool Hidden)> _collectHiddenStack = new();

    // The pre-validated record decision for each entry of _geometryDirtyBuffer, by INDEX (see RecordStructuralFrame).
    private readonly List<PartialRecord> _dirtyDecisions = new();

    // PLAN, then COMMIT: a refusal must leave the recorder EXACTLY as it found it. The full-walk fallback re-derives the
    // scene from the components' dirty flags, so anything this pass half-rendered would look CLEAN to it and a new tile
    // would never be drawn again. Nothing is rendered/ranked/mirrored until the whole frame is known to be placeable.
    private bool RecordStructuralFrame(IRootVisualComponent visualRoot, RenderPacket packet)
    {
        // The ranks describe the tree of the last full walk. A different root (or none yet) - nothing to splice into.
        if (!ReferenceEquals(_lastVisualRoot, visualRoot) || !HasRank(visualRoot))
        {
            return GaveUp("otherRoot");
        }
        var planStart = System.Diagnostics.Stopwatch.GetTimestamp();
        Core.Diagnostics.RuntimeStats.LastRecordStructuralMarks = 0;
        Core.Diagnostics.RuntimeStats.LastRecordPlanScans = 0;
        Core.Diagnostics.RuntimeStats.LastRecordPlanRuns = 0;
        Core.Diagnostics.RuntimeStats.LastRecordPlanParents = 0;
        if (!PlanStructuralChange())
        {
            // Ran out of rank SPACE, not information (each insert into a gap halves it). Renumbering is cheap - an
            // order-only walk + a re-sort - unlike re-recording the whole tree, so don't fall back for it.
            if (!_needRenumber) return GaveUp("cannotPlace");

            RenumberOrder(visualRoot, packet);
            if (!PlanStructuralChange()) return GaveUp("cannotPlaceAfterRenumber");

            // What the plan took out of the order (moved under something hidden) must not be put back by the renumber.
            if (_removedSet.Count > 0) packet.Reranks.RemoveAll(r => _removedSet.Contains(r.Key));
        }

        // The geometry-dirty components ride along (as in a Partial). Pre-validate against the PLAN before anything
        // renders - a dirty component the partial path cannot place is a refusal, and it must be found first.
        Core.Diagnostics.RuntimeStats.LastRecordPlanOnlyMs = System.Diagnostics.Stopwatch.GetElapsedTime(planStart).TotalMilliseconds;

        Dirty.SnapshotGeometryInto(_geometryDirtyBuffer);
        Core.Diagnostics.RuntimeStats.LastRecordDirty = _geometryDirtyBuffer.Count;
        // STORED, positionally: the commit loop below walks this very buffer again and would otherwise re-derive every one
        // of these decisions - the same ancestor walk, twice per component per frame. Skip is the placeholder for the
        // entries this loop steps over; the commit loop steps over exactly the same ones.
        _dirtyDecisions.Clear();
        foreach (var component in _geometryDirtyBuffer)
        {
            if (_plannedSet.Contains(component) || _removedSet.Contains(component))
            {
                _dirtyDecisions.Add(PartialRecord.Skip);
                continue;
            }

            var decision = ClassifyReRender(component);
            if (decision == PartialRecord.Fallback) return GaveUp($"dirtyNotPlaceable<{component.GetType().Name}>");
            _dirtyDecisions.Add(decision);
        }
        Core.Diagnostics.RuntimeStats.LastRecordPlanMs = System.Diagnostics.Stopwatch.GetElapsedTime(planStart).TotalMilliseconds;

        // ---- COMMIT: from here nothing can refuse. ----
        _structRecorded.Clear();
        foreach (var (component, rank) in _plannedList) RankAndRecord(component, rank, packet);
        foreach (var component in _removedList) FreeComponent(component, packet, detached: true);
        foreach (var component in _undrawnList) FreeComponent(component, packet, detached: false);

        for (var i = 0; i < _geometryDirtyBuffer.Count; i++)
        {
            var component = _geometryDirtyBuffer[i];
            if (_structRecorded.Contains(component) || _removedSet.Contains(component)) continue;
            RecordReRender(component, packet, _dirtyDecisions[i]);   // pre-validated above: it cannot fall back now
        }

        Dirty.SnapshotPaintInto(_paintDirtyBuffer);
        foreach (var component in _paintDirtyBuffer)
        {
            if (!_removedSet.Contains(component)) packet.PartialDirty.Add(component);
        }

        // A component's Render can mark MORE geometry dirty (an image decode). Those marks clear with the rest, so a
        // component that arrived mid-pass would be lost and stay dirty forever - force a full walk NEXT frame instead
        // (the request keeps it from being dropped; the loop only runs when something asks - see LoopSignal).
        if (Dirty.GeometryCount != _geometryDirtyBuffer.Count)
        {
            _forceFullNextFrame = true;
            Dirty.Dispatcher?.Request();
        }

        // A splice changes WHICH units exist and where they sit, so the applier re-bakes every transform and re-walks the
        // draw (no op-stream replay). That cost lands on the render thread - the point of moving the record off the loop.
        packet.IsTransformDirty = true;
        packet.ClearMemos = true;
        Dirty.SnapshotNodesInto(packet.MovedNodes);
        Dirty.SnapshotMovedInto(_movedBuf);
        return true;
    }

    // Re-derive the paint order with FRESH GAPS and nothing else: only the NUMBERS change, so each group just moves to its
    // new sorted place (the applier re-sorts on the Reranks below). No Render, no draw commands, no unit work.
    private void RenumberOrder(IRootVisualComponent visualRoot, RenderPacket packet)
    {
        packet.Renumbered = true;
        _rankedBeforeRenumber.Clear();
        foreach (var ranked in _orderByControl.Keys) _rankedBeforeRenumber.Add(ranked);
        _orderByControl.Clear();

        var stack = _walkStack;
        var visited = _walkVisited;
        stack.Clear();
        visited.Clear();
        stack.Push((visualRoot, false));
        long order = 0;

        while (stack.Count > 0)
        {
            var (component, hiddenByAncestor) = stack.Pop();
            // Same rule as the full walk: only COLLAPSED leaves the order. A hidden element keeps its rank, so coming
            // back is a refill of a group that never moved rather than a placement.
            if (component.Visibility == Visibility.Collapsed) continue;
            // ...but what came under something hidden after it was hidden left the order (PlanNewChildren) and waits to
            // be shown; ranking it here would put its retained group back on screen.
            var hidden = hiddenByAncestor || component.Visibility != Visibility.Visible;
            if (hidden && !_rankedBeforeRenumber.Contains(component)) continue;
            if (!visited.Add(component)) continue;

            _orderByControl[component] = order;
            // Only a component that holds a group has one to move; the rest just need the number.
            if (HoldsGroup(component)) packet.Reranks.Add(new KeyValuePair<IUIComponent, long>(component, order));
            order += OrderGap;

            PushChildrenInPaintOrder(stack, component.VisualChildren, hidden);
        }

        _rankedBeforeRenumber.Clear();
        _needRenumber = false;
    }

    // Names the give-up so a full walk in the trace says WHY it is one.
    private static bool GaveUp(string reason)
    {
        if (Core.Diagnostics.FrameTrace.Enabled) Core.Diagnostics.FrameTrace.FullWalkReason = reason;
        return false;
    }

    private bool PlanStructuralChange()
    {
        _needRenumber = false;
        _rankWalkBroken = false;
        // The sibling index describes the tree as it stands NOW. A plan only reads the tree, so it is good for the whole
        // of one - but a renumber runs a SECOND plan, and between frames the tree really does change.
        _nextSibling.Clear();
        _siblingsIndexed.Clear();
        Dirty.SnapshotStructuralInto(_structuralBuf);
        Core.Diagnostics.RuntimeStats.LastRecordStructuralMarks += _structuralBuf.Count;
        _placeRoots.Clear();
        _addsByParent.Clear();
        _plannedList.Clear();
        _plannedSet.Clear();
        _plannedRanks.Clear();
        _plannedHidden.Clear();
        _removedList.Clear();
        _undrawnList.Clear();
        _removedSet.Clear();

        // 1. Classify by CURRENT state: a container removed and re-added in the same frame (a recycled tile) is an ADD.
        foreach (var component in _structuralBuf)
        {
            if (component == null || !IsDrawn(component)) continue;

            // Climb to the OUTERMOST unranked component. A new subtree is assembled BEFORE it is attached, so all its
            // marks resolve to the same root here - which is what makes the run contiguous.
            var top = component;
            while (top.VisualParent != null && !HasRank(top.VisualParent)) top = top.VisualParent;
            if (top.VisualParent == null) continue;   // the visual root itself - it never moves

            _placeRoots.Add(top);
        }

        // 2. Group by parent: a run of new siblings shares one rank gap, so they must be ranked together.
        foreach (var component in _placeRoots)
        {
            var parent = component.VisualParent;
            if (!HasRank(parent))   // the climb should have made this impossible - refuse rather than guess
            {

                return false;
            }
            if (!_addsByParent.TryGetValue(parent, out var list))
            {
                list = new List<IUIComponent>();
                _addsByParent[parent] = list;
            }
            list.Add(component);
        }

        foreach (var (parent, _) in _addsByParent)
            if (!PlanNewChildren(parent)) return GaveUp($"newChildren<{parent.GetType().Name}>");

        // A walk that ran past what the tree could hold says the tree is malformed - the same child twice under one
        // parent, or a component that is its own ancestor. Nothing here can place that; the full walk can.
        if (_rankWalkBroken) return GaveUp("cyclicTree");

        // 3. What LEFT the drawn set. The subtree is still intact (a detach doesn't tear it apart), so walk it; anything
        //    inside that actually MOVED was planned above and is skipped.
        foreach (var component in _structuralBuf)
        {
            if (component == null || IsDrawn(component)) continue;
            PlanRemoval(component);
        }

        return true;
    }

    // Rank every component of every NEW subtree under one parent strictly between its ranked neighbors - no existing
    // component is renumbered. Neighbors come from TWO index maps built in ONE pass over the children, NOT a per-run
    // sibling re-scan: recycled skeleton cards split the adds into many runs, so that re-scan was O(children x runs).
    private bool PlanNewChildren(IUIComponent parent)
    {
        Core.Diagnostics.RuntimeStats.LastRecordPlanParents++;
        ChildrenInPaintOrder(parent, _childBuf); Core.Diagnostics.RuntimeStats.ScansParent += _childBuf.Count;

        // Hidden is inherited: what arrives under a hidden parent paints nothing, so it leaves the order as anything
        // hidden does - with a rank it had elsewhere - and takes a place when it is shown.
        for (var a = parent; a != null; a = a.VisualParent)
        {
            if (a.Visibility != Visibility.Hidden) continue;
            foreach (var child in _childBuf)
                if (_placeRoots.Contains(child)) PlanRemoval(child);
            return true;
        }

        BuildNeighborMaps(parent);

        for (var i = 0; i < _childBuf.Count; i++)
        {
            // Placed already, with a subtree an outer run of this plan carried: a second placement would win the commit
            // with ranks read before that outer one moved.
            if (!_placeRoots.Contains(_childBuf[i]) || _plannedSet.Contains(_childBuf[i])) continue;

            // The contiguous RUN of new children starting here: one gap serves them all.
            var j = i;
            while (j + 1 < _childBuf.Count && _placeRoots.Contains(_childBuf[j + 1]) && !_plannedSet.Contains(_childBuf[j + 1])) j++;

            Core.Diagnostics.RuntimeStats.LastRecordPlanRuns++;

            // The rank immediately BEFORE the run: walk back over hidden siblings to the nearest visible one that HAS a
            // rank (incl. a tile an earlier run of this plan just placed), take the last rank in its subtree; none -> the parent.
            long prev;
            if (!TryRankBefore(i, parent, out prev)) return false;

            // ...and immediately AFTER it: the nearest visible sibling not itself being placed (a later run squeezes
            // between our last rank and this same anchor), else whatever follows the parent's whole subtree.
            var after = _nextAnchor[j];
            var next = after >= 0 ? RankOf(_childBuf[after]) : SuccessorRank(parent);

            // The run's subtrees in paint order - the sequence of ranks to hand out.
            _subtreeBuf.Clear();
            for (var k = i; k <= j; k++) CollectSubtreeInPaintOrder(_childBuf[k], _subtreeBuf);

            var needed = _subtreeBuf.Count;
            if (needed == 0) { i = j; continue; }

            long step;
            if (next == long.MaxValue) step = OrderGap;   // appending at the end: there is always room
            else
            {
                step = (next - prev) / (needed + 1);
                if (step < 1)
                {

                    _needRenumber = true;   // not a refusal - just a renumber, then this plan runs again with room to spare
                    return false;
                }
            }

            var cursor = prev;
            foreach (var component in _subtreeBuf)
            {
                cursor += step;
                _plannedList.Add((component, cursor));
                _plannedSet.Add(component);
                _plannedRanks[component] = cursor;   // ...so a LATER run of this same plan can place itself against it
            }

            i = j;
        }
        return true;
    }

    // Whether others are placed around it. A HIDDEN one draws nothing but keeps its rank, and is drawn at it when shown:
    // passed over, it would come back among those placed since. One with no rank waits for a place of its own.
    private bool HoldsPlace(IUIComponent component) =>
        component.Visibility == Visibility.Visible ||
        component.Visibility == Visibility.Hidden && HasPlannedRank(component);

    // One pass over the parent's children, giving each position two anchors: _prevVisible[i] = nearest sibling before i
    // that holds a place; _nextAnchor[i] = nearest such sibling after i that has a rank and isn't being placed itself.
    // Per-run lookup is then O(1) instead of a walk of the whole sibling list.
    private void BuildNeighborMaps(IUIComponent parent)
    {
        var count = _childBuf.Count;
        _prevVisible.Clear();
        _nextAnchor.Clear();
        for (var i = 0; i < count; i++) { _prevVisible.Add(-1); _nextAnchor.Add(-1); }

        // SPANS over the three lists. These two loops walk EVERY child of the parent - up to 21 000 on the tile panel,
        // twice - and a List<T> indexer is a call plus a bounds check on each of those. The spans are taken after the
        // fills above and nothing here resizes a list, so they stay valid for the walk.
        var children = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_childBuf);
        var prev = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_prevVisible);
        var next = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_nextAnchor);

        var lastVisible = -1;
        for (var i = 0; i < count; i++)
        {
            prev[i] = lastVisible;
            // A new one has its place by the time a later run asks for it.
            if (HoldsPlace(children[i]) || _placeRoots.Contains(children[i])) lastVisible = i;
        }

        var nextAnchored = -1;
        for (var i = count - 1; i >= 0; i--)
        {
            next[i] = nextAnchored;
            var child = children[i];
            if (HoldsPlace(child) && !_placeRoots.Contains(child) && HasRank(child)) nextAnchored = i;
        }
    }

    // The rank the run at `i` comes AFTER: the last rank inside the subtree of the nearest PAINTED sibling before it that
    // holds a rank (committed or planned by an earlier run); none painted before -> the parent. Fails when a painted
    // sibling holds no rank at all - it entered with nothing naming it, so the splice has nothing to place against.
    private bool TryRankBefore(int i, IUIComponent parent, out long rank)
    {
        rank = 0;
        var at = _prevVisible[i];
        if (at < 0)
        {
            // Nothing is painted before it: the parent bounds the run - at the rank THIS plan gives it, when it gives one.
            // Read from the committed map, a parent re-placed earlier in the same plan handed its old rank to a child, and
            // the child was drawn under the parent's own background.
            return TryPlannedRank(parent, out rank);
        }

        var before = _childBuf[at];
        if (!HasPlannedRank(before)) return false;   // painted, but unnamed - not locally decidable
        return TryLastRankOfSubtree(before, out rank);
    }

    // A subtree that left the drawn set: detached components free their units; hidden ones keep them for a cheap re-show.
    // Either way rank and frozen layout are dropped.
    private void PlanRemoval(IUIComponent component)
    {
        _subtreeStack.Clear();
        _subtreeStack.Push(component);
        while (_subtreeStack.Count > 0)
        {
            var c = _subtreeStack.Pop();
            if (_plannedSet.Contains(c)) continue;   // it did not leave - it MOVED, and was planned above

            // Ask the mirror of the applier's groups (_recordedUnits), NOT the rank: the rank is dropped the moment a
            // component leaves the drawn set, so a component whose rank was gone but whose GROUP still existed was silently
            // skipped - the applier went on painting it, frozen at its last slot on top of real content (the stuck skeleton card).
            var known = HoldsGroup(c) || HasRank(c);
            if (known && _removedSet.Add(c))
            {
                // Hidden keeps its units; so does PARKED - out of the tree on purpose and coming back, which is the whole
                // point of the mark. Only an unmarked detach means gone.
                if (c.IsAttachedToVisualTree || c.IsParked) _undrawnList.Add(c);
                else _removedList.Add(c);
            }

            // Descend regardless of the child's own visibility: the whole subtree stops being drawn with its root.
            foreach (var child in c.VisualChildren) _subtreeStack.Push(child);
        }
    }

    // Give one component its new rank: a re-record when it draws something new (a freshly realized tile), or just the rank
    // when it still has its units and only moved in the order (a recycled container re-added at another index).
    private void RankAndRecord(IUIComponent component, long rank, RenderPacket packet)
    {
        _orderByControl[component] = rank;
        _structRecorded.Add(component);

        if (component.IsGeometryValid && HoldsUnits(component))
        {
            packet.Reranks.Add(new KeyValuePair<IUIComponent, long>(component, rank));
            return;
        }

        var wasGeometryValid = component.IsGeometryValid;
        var renderStart = System.Diagnostics.Stopwatch.GetTimestamp();
        _drawingContextInternal.Clear();
        component.Render(_drawingContext);   // rendered even when hidden: that is what consumes its dirty flag
        Core.Diagnostics.RuntimeStats.LastRecordRenderMs += System.Diagnostics.Stopwatch.GetElapsedTime(renderStart).TotalMilliseconds;

        // Hidden holds its place and draws nothing, as in the full walk.
        if (_plannedHidden.Contains(component))
        {
            packet.Draws.Add(new ComponentDraw(component, CopyCommands(System.Array.Empty<Core.Graphics.IDrawCommand>()), false, rank, true));
            MirrorUnits(component, 0, false);
            return;
        }

        var copyStart = System.Diagnostics.Stopwatch.GetTimestamp();
        var commands = CopyCommands(_drawingContextInternal.GetDrawCommands());
        Core.Diagnostics.RuntimeStats.LastRecordCopyMs += System.Diagnostics.Stopwatch.GetElapsedTime(copyStart).TotalMilliseconds;
        // Only when it really re-recorded: a component that was already geometry-VALID no-ops inside Render, so its empty
        // command list says "nothing was re-recorded", not "it draws nothing".
        if (!wasGeometryValid) component.DrawsNothing = commands.Count == 0;
        if (commands.Count == 0)
        {
            Core.Diagnostics.RuntimeStats.LastRecordEmptyDraws++;
        }

        packet.Draws.Add(new ComponentDraw(component, commands, wasGeometryValid, rank, true));
        MirrorUnits(component, commands.Count, wasGeometryValid);
    }

    // COMMIT a planned removal. Both fates drop the RANK and the frozen layout (re-frozen on return); they differ in the
    // units - a DETACHED component's are freed, a HIDDEN one's stay (and so does its mirror entry, for a re-show).
    private void FreeComponent(IUIComponent component, RenderPacket packet, bool detached)
    {
        _orderByControl.Remove(component);
        _snap.Remove(component);

        if (detached)
        {
            _recordedUnits.Remove(component);
            packet.Removed.Add(component);
        }
        else
        {
            packet.Undrawn.Add(component);
        }
    }

    // The LAST rank inside a component's painted subtree (its deepest last-painted descendant) - the rank a sibling
    // appended after it must come after. Fails if the subtree is not ranked (nothing to interpolate against).
    private bool TryLastRankOfSubtree(IUIComponent component, out long rank)
    {
        if (!TryPlannedRank(component, out rank)) return false;

        var last = component;
        while (true)
        {
            ChildrenInPaintOrder(last, _childBuf2); Core.Diagnostics.RuntimeStats.ScansLastRank += _childBuf2.Count;
            IUIComponent tail = null;
            for (var i = _childBuf2.Count - 1; i >= 0; i--)
            {
                var candidate = _childBuf2[i];   // read ONCE - this ran three indexer calls on the same element
                if (HoldsPlace(candidate) && HasPlannedRank(candidate)) { tail = candidate; break; }
            }
            if (tail == null) break;
            last = tail;
        }
        return TryPlannedRank(last, out rank);
    }

    // The rank painted immediately AFTER a component's whole subtree: its next painted sibling, else its parent's, up to
    // the root. long.MaxValue = nothing follows (the run appends at the very end).
    private long SuccessorRank(IUIComponent component)
    {
        // Both walks are bounded, so a malformed tree (a duplicated child, a cycle) refuses the plan instead of hanging.
        var steps = 0;
        var links = _nextSibling.Count;

        for (var c = component; c?.VisualParent != null; c = c.VisualParent)
        {
            if (++steps > MaxTreeDepth) return Broken();

            IndexSiblings(c.VisualParent);
            links = _nextSibling.Count;

            var walked = 0;
            for (var s = NextSibling(c); s != null; s = NextSibling(s))
            {
                if (++walked > links) return Broken();
                if (HoldsPlace(s) && TryPlannedRank(s, out var rank)) return rank;
            }
        }

        return long.MaxValue;

        long Broken()
        {
            _rankWalkBroken = true;
            return long.MaxValue;
        }
    }

    // Deep enough for any real tree and far short of what a cycle reaches.
    internal const int MaxTreeDepth = 4096;

    // A walk above ran past what the tree could honestly hold. The plan cannot be trusted and is given up.
    private bool _rankWalkBroken;

    // Next painted sibling per child, built once per parent per plan rather than rescanning siblings per placement.
    private readonly Dictionary<IUIComponent, IUIComponent> _nextSibling = new();
    private readonly HashSet<IUIComponent> _siblingsIndexed = new();

    private void IndexSiblings(IUIComponent parent)
    {
        if (!_siblingsIndexed.Add(parent)) return;

        ChildrenInPaintOrder(parent, _childBuf2);
        Core.Diagnostics.RuntimeStats.ScansSuccessor += _childBuf2.Count;
        // Span + carry the NEXT element into the following iteration: the list was indexed twice per step (i and i+1) for
        // the same elements, and this runs over the whole child list of every parent a plan touches.
        var siblings = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_childBuf2);
        for (var i = 0; i + 1 < siblings.Length; i++) _nextSibling[siblings[i]] = siblings[i + 1];
    }

    private IUIComponent NextSibling(IUIComponent component) =>
        _nextSibling.TryGetValue(component, out var next) ? next : null;

    // A component's subtree in paint order, as the full walk orders it: COLLAPSED leaves, HIDDEN stays - inherited by
    // what is under it, and marked in _plannedHidden so it is ranked but draws nothing. A hidden part keeps its rank to
    // come back in place, and that place is among the neighbors of the subtree it is placed with now. Iterative with a
    // reused stack (the recursive version allocated an array per node per structural frame).
    private void CollectSubtreeInPaintOrder(IUIComponent root, List<IUIComponent> into)
    {
        _collectHiddenStack.Clear();
        _collectHiddenStack.Push((root, false));
        while (_collectHiddenStack.Count > 0)
        {
            var (component, hiddenByAncestor) = _collectHiddenStack.Pop();
            if (component.Visibility == Visibility.Collapsed) continue;

            var hidden = hiddenByAncestor || component.Visibility != Visibility.Visible;
            into.Add(component);
            if (hidden) _plannedHidden.Add(component);

            // Push reversed, so they pop in paint order.
            ChildrenInPaintOrder(component, _localChildBuf); Core.Diagnostics.RuntimeStats.ScansCollect += _localChildBuf.Count;
            for (var i = _localChildBuf.Count - 1; i >= 0; i--) _collectHiddenStack.Push((_localChildBuf[i], hidden));
        }
    }

    // A component's children in PAINT order (drawn first = underneath) - the same precedence the full walk's stack uses.
    internal static void ChildrenInPaintOrder(IUIComponent parent, List<IUIComponent> into)
    {
        PaintOrderOf(parent, into);
        Core.Diagnostics.RuntimeStats.LastRecordPlanScans += into.Count;
    }

    /// <summary>What shows of <paramref name="root"/>'s subtree, each element before its children, in the order the window
    /// paints it - a child lowered by ZIndex under its siblings - for an overlay stage that records a flat list.</summary>
    internal static void FlattenInPaintOrder(IUIComponent root, List<IUIComponent> into)
    {
        var pending = new Stack<(IUIComponent Node, bool Hidden)>();
        pending.Push((root, false));
        while (pending.Count > 0)
        {
            var node = pending.Pop().Node;
            if (node == null || node.Visibility != Visibility.Visible) continue;

            into.Add(node);
            PushChildrenInPaintOrder(pending, node.VisualChildren, false);
        }
    }

    /// <summary>The children in paint order, as <see cref="ChildrenInPaintOrder"/>, for a walk that is no record plan -
    /// one that prints - and so counts no scans.</summary>
    internal static void PaintOrderOf(IUIComponent parent, List<IUIComponent> into)
    {
        into.Clear();
        foreach (var child in parent.VisualChildren) into.Add(child);

        var anyZ = false;
        foreach (var child in into)
            if (child.ZIndex != 0) { anyZ = true; break; }
        if (!anyZ) return;

        // Stable sort by ZIndex (document order within a Z), mirroring PushChildrenInPaintOrder / the hit-test's ZSort.
        var ordered = into.Select((child, index) => (child, index))
            .OrderBy(x => x.child.ZIndex)
            .ThenBy(x => x.index)
            .Select(x => x.child)
            .ToArray();
        into.Clear();
        into.AddRange(ordered);
    }

}
