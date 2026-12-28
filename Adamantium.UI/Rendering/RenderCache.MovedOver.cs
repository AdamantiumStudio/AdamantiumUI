using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;

namespace Adamantium.UI.Rendering;

// What is recorded between two flushes is drawn by kind and not by paint rank, as nothing in it overlapped then. An
// element that moves can come to overlap it later: the frame is recorded anew, with a flush on either side of that
// element's subtree, so wherever it goes next it is drawn at its own rank.
public partial class RenderCache
{
    private readonly HashSet<IUIComponent> _drawnApart = new();
    private readonly HashSet<IUIComponent> _movers = new();
    private readonly List<LayerDraw> _layerDraws = new();
    private readonly Dictionary<RenderLayer, (int First, int Count)> _drawsByLayer = new();

    private void DrawApartWhatMovedOutOfOrder()
    {
        _movers.UnionWith(_compositedOwners);
        _movers.UnionWith(_movedNodesBuf);
        _movers.UnionWith(_movedOwnersBuf);
        _drawnApart.IntersectWith(_movers);
        foreach (var mover in _movers)
        {
            if (_drawnApart.Contains(mover) || !MovedOutOfOrder(mover)) continue;

            _drawnApart.Add(mover);
            StreamStaleBecause("movedOutOfOrder");
        }

        _movers.Clear();
        _layerDraws.Clear();
        _drawsByLayer.Clear();
    }

    private IUIComponent DrawnApartWith(IUIComponent component)
    {
        if (_drawnApart.Count == 0) return null;

        // The nearest one: an element moving inside another that moves is drawn apart from it too.
        for (var at = component; at != null; at = ApplySnap(at).RenderParent)
        {
            if (_drawnApart.Contains(at)) return at;
        }

        return null;
    }

    private bool MovedOutOfOrder(IUIComponent mover)
    {
        var inside = GroupWithin(mover);
        if (inside < 0) return false;

        // The groups of a subtree stand together: no other element's rank is among theirs.
        var from = EdgeOfSubtree(mover, inside, -1);
        var to = EdgeOfSubtree(mover, inside, 1);
        long first = _groups[from].Order, last = _groups[to].Order;
        var bounds = Rect.Empty;
        foreach (var layer in _layers)
        {
            if (layer.OpCount == 0 || layer.RankFirst > last || layer.RankLast < first) continue;
            if (!MayBeOutOfOrder(layer, from, to)) continue;

            // What scrolls holds thousands of elements: they are measured only once something may be out of order.
            if (bounds.IsEmpty) bounds = BoundsOfGroups(from, to);
            if (DrawnOutOfOrder(DrawsOf(layer), first, last, bounds)) return true;
        }

        return false;
    }

    private int GroupWithin(IUIComponent component)
    {
        if (_groupById.TryGetValue(component.RenderId, out var group) && group.InOrder)
        {
            return FirstGroupAfter(group.Order - 1);
        }

        foreach (var child in component.VisualChildren)
        {
            var found = GroupWithin(child);
            if (found >= 0) return found;
        }

        return -1;
    }

    private int EdgeOfSubtree(IUIComponent root, int inside, int direction)
    {
        var step = 1;
        while (IsGroupWithin(root, inside + direction * step))
        {
            inside += direction * step;
            step *= 2;
        }

        for (; step > 0; step /= 2)
        {
            if (IsGroupWithin(root, inside + direction * step)) inside += direction * step;
        }

        return inside;
    }

    private bool IsGroupWithin(IUIComponent root, int index)
    {
        if (index < 0 || index >= _groups.Count) return false;

        for (var at = _groups[index].Component; at != null; at = ApplySnap(at).RenderParent)
        {
            if (ReferenceEquals(at, root)) return true;
        }

        return false;
    }

    private Rect BoundsOfGroups(int from, int to)
    {
        var bounds = Rect.Empty;
        for (var i = from; i <= to; i++)
        {
            foreach (var unit in _groups[i].Units)
            {
                var drawn = DrawnBounds(unit);
                bounds = bounds.IsEmpty ? drawn : Union(bounds, drawn);
            }
        }

        return bounds;
    }

    private bool MayBeOutOfOrder(RenderLayer layer, int from, int to)
    {
        // By the ranks an op may hold, which start where its cycle did: one said to hold the subtree may hold none of it.
        long first = _groups[from].Order, last = _groups[to].Order;
        bool ownDrawn = false, laterDrawn = false;
        for (var i = layer.OpFirst; i < layer.OpFirst + layer.OpCount; i++)
        {
            ref readonly var op = ref CollectionsMarshal.AsSpan(_ops)[i];
            if (op.Kind is not (RenderOpKind.Unit or RenderOpKind.Segment or RenderOpKind.InstancedFlush)) continue;

            var hasEarlier = op.OrderFirst < first && AnyDrawn(FirstGroupAfter(op.OrderFirst - 1), from);
            var hasLater = op.Order > last && AnyDrawn(to + 1, FirstGroupAfter(op.Order));
            if (ownDrawn && hasEarlier) return true;

            if (op.OrderFirst <= last && op.Order >= first)
            {
                if (laterDrawn || op.Kind == RenderOpKind.InstancedFlush && (hasEarlier || hasLater)) return true;

                ownDrawn = true;
            }

            laterDrawn |= hasLater;
        }

        return false;
    }

    private bool AnyDrawn(int from, int end)
    {
        for (var i = from; i < end; i++)
        {
            if (_groups[i].Units.Count > 0) return true;
        }

        return false;
    }

    private Rect DrawnBounds(IRenderUnit unit)
    {
        var world = World(unit.Component);
        return Union(DirectBounds(unit, world), LogicalBounds(unit.Component, world));
    }

    private static bool DrawnOutOfOrder(ReadOnlySpan<LayerDraw> draws, long first, long last, Rect bounds)
    {
        var firstOwn = int.MaxValue;
        var lastOwn = -1;
        foreach (ref readonly var draw in draws)
        {
            if (draw.Rank < first || draw.Rank > last) continue;

            firstOwn = Math.Min(firstOwn, draw.Op);
            lastOwn = Math.Max(lastOwn, draw.Op);
        }

        if (lastOwn < 0) return false;

        // An earlier element drawn after some of the subtree, or a later one before it, where the subtree now is.
        foreach (ref readonly var draw in draws)
        {
            var isOut = draw.Rank < first ? draw.Op > firstOwn || draw.ByForm && draw.Op == firstOwn
                : draw.Rank > last && (draw.Op < lastOwn || draw.ByForm && draw.Op == lastOwn);
            if (isOut && Overlaps(draw.Bounds, bounds)) return true;
        }

        return false;
    }

    private ReadOnlySpan<LayerDraw> DrawsOf(RenderLayer layer)
    {
        if (!_drawsByLayer.TryGetValue(layer, out var range))
        {
            var start = _layerDraws.Count;
            for (var i = layer.OpFirst; i < layer.OpFirst + layer.OpCount; i++)
            {
                ListDraws(i);
            }

            _drawsByLayer[layer] = range = (start, _layerDraws.Count - start);
        }

        return CollectionsMarshal.AsSpan(_layerDraws).Slice(range.First, range.Count);
    }

    private void ListDraws(int index)
    {
        var op = _ops[index];
        if (op.Kind == RenderOpKind.Unit)
        {
            _layerDraws.Add(new LayerDraw(index, false, op.Order, Cloned(op.Unit) ? Everywhere : DrawnBounds(op.Unit)));
            return;
        }

        if (op.Kind != RenderOpKind.Segment && op.Kind != RenderOpKind.InstancedFlush) return;

        var arena = op.Kind == RenderOpKind.Segment ? ArenaOf(op.Batch) : null;
        var range = arena != null ? arena.SegmentRange(op.SegId) : default;
        for (var i = FirstGroupAfter(op.OrderFirst - 1); i < _groups.Count && _groups[i].Order <= op.Order; i++)
        {
            var group = _groups[i];

            // Of a cloned one only the last copy is described: it may be anywhere.
            if (_clonedWhenRecorded.Contains(group))
            {
                _layerDraws.Add(new LayerDraw(index, arena == null, group.Order, Everywhere));
                continue;
            }

            var noted = arena != null && FirstRunIn(group, arena, range) >= 0;
            foreach (var unit in group.Units)
            {
                if (noted || (arena != null ? FirstRecordIn(unit, arena, range) >= 0 : FilledIn(op, unit)))
                {
                    _layerDraws.Add(new LayerDraw(index, arena == null, group.Order, BoundsIn(arena, unit)));
                }
            }
        }
    }
}
