using System;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Rendering.RenderUnits;

namespace Adamantium.UI.Rendering;

// Where a control that drew nothing until now goes in the recorded stream: after every draw it covers and before every
// draw that covers it. Draws it does not meet are free to be on either side.
public partial class RenderCache
{
    // The index its op goes to, a batch with draws on both sides cut to make room; -1 when no index fits, for the ops of
    // a layer are in the order of its batches and not of the ranks, and only a walk can draw it then.
    private int OpIndexForNewcomer(GroupPatch newcomer)
    {
        var rank = newcomer.Group.Order;

        // The layers are ordered and do not overlap, so only the ops of the one that reaches this rank are looked at.
        RenderLayer home = null;
        foreach (var layer in _layers)
        {
            if (layer.OpCount == 0 || layer.RankLast < rank) continue;
            home = layer;
            break;
        }

        if (home == null) return _ops.Count;
        if (!home.Covers(rank)) return home.OpFirst;

        var bounds = BoundsOf(newcomer);
        var afterCovered = home.OpFirst;
        var firstOver = -1;
        for (var i = home.OpFirst; i < home.OpFirst + home.OpCount; i++)
        {
            var side = SideOf(_ops[i], rank, bounds);
            if (side == PaintSide.Both)
            {
                if (!CutAtRank(i, rank)) return -1;
                side = PaintSide.Under;   // the half over the newcomer is the next op now
            }

            if (side == PaintSide.Over && firstOver < 0) firstOver = i;
            if (side != PaintSide.Under) continue;
            if (firstOver >= 0) return -1;
            afterCovered = i + 1;
        }

        // Among the draws it does not meet it goes after the earlier ones, for they may move. Only the batch it follows is
        // cut at its rank: a cut costs a draw, and for the others it would buy nothing yet.
        var at = firstOver < 0 ? home.OpFirst + home.OpCount : firstOver;
        if (afterCovered > home.OpFirst && _ops[afterCovered - 1].Order > rank && CutAtRank(afterCovered - 1, rank)) at++;
        while (at > afterCovered && _ops[at - 1].Order > rank && !GoesBefore(_ops[at - 1], newcomer)) at--;

        // Never straight after a Scissor op: that one is for the draw that FOLLOWS it.
        while (at > afterCovered && _ops[at - 1].Kind == RenderOpKind.Scissor) at--;
        return at;
    }

    // Whether a batch the newcomer does not meet goes before it all the same: it holds earlier draws, and a walk flushes
    // it no later than the newcomer's own.
    private bool GoesBefore(in RenderOp op, GroupPatch newcomer) =>
        op.Kind is RenderOpKind.Segment or RenderOpKind.InstancedFlush &&
        LayerOf(op.Batch) <= LayerOf(newcomer.Arena.BatchId) &&
        DrawsWhere(op, op.OrderFirst, newcomer.Group.Order - 1, Everywhere);

    private BatchLayer LayerOf(byte batchId)
    {
        foreach (var batch in _batches)
        {
            if (batch.BatchId == batchId) return batch.Layer;
        }

        return default;
    }

    // By where the draws are now: the box a segment was recorded with does not follow what moves in it.
    private PaintSide SideOf(in RenderOp op, long rank, Rect newcomer)
    {
        if (op.Kind == RenderOpKind.Scissor) return PaintSide.Apart;

        if (op.Kind == RenderOpKind.Unit && !Cloned(op.Unit) &&
            !Overlaps(DirectBounds(op.Unit, World(op.Unit.Component)), newcomer))
        {
            return PaintSide.Apart;
        }

        if (op.Kind != RenderOpKind.Segment && op.Kind != RenderOpKind.InstancedFlush)
        {
            return op.Order <= rank ? PaintSide.Under : PaintSide.Over;
        }

        var under = DrawsWhere(op, op.OrderFirst, Math.Min(op.Order, rank - 1), newcomer);
        var over = DrawsWhere(op, Math.Max(op.OrderFirst, rank + 1), op.Order, newcomer);
        if (under) return over ? PaintSide.Both : PaintSide.Under;
        if (over) return PaintSide.Over;
        if (op.OrderFirst <= rank && op.Order > rank) LayerProbe.SplitsAvoided++;
        return PaintSide.Apart;
    }

    // Whether a control ranked from first to last draws something in this batch where the newcomer does.
    private bool DrawsWhere(in RenderOp op, long first, long last, Rect newcomer)
    {
        if (first > last) return false;

        var arena = op.Kind == RenderOpKind.Segment ? ArenaOf(op.Batch) : null;
        var range = arena != null ? arena.SegmentRange(op.SegId) : default;
        for (var i = FirstGroupAfter(first - 1); i < _groups.Count && _groups[i].Order <= last; i++)
        {
            var group = _groups[i];

            // Of a cloned one only the last copy is described: it may be anywhere.
            if (_clonedWhenRecorded.Contains(group)) return true;

            // A hidden one keeps its slots and comes back to them, nobody knows how large.
            if (group.Units.Count == 0)
            {
                if (KeepsSlotsIn(op, group)) return true;
                continue;
            }

            var noted = arena != null && FirstRunIn(group, arena, range) >= 0;
            foreach (var unit in group.Units)
            {
                var drawn = noted || (arena != null ? FirstRecordIn(unit, arena, range) >= 0 : FilledIn(op, unit));
                if (drawn && Overlaps(BoundsIn(arena, unit), newcomer)) return true;
            }
        }

        return false;
    }

    private bool KeepsSlotsIn(in RenderOp op, ControlGroup group)
    {
        var arena = op.Kind == RenderOpKind.Segment ? ArenaOf(op.Batch) : group.Arena;
        return arena != null && arena.OpKind == op.Kind && FirstRunIn(group, arena, arena.SegmentRange(op.SegId)) >= 0;
    }

    // Only a solid fill is known by its slot; the others are in some flush, and this one may be it.
    private bool FilledIn(in RenderOp flush, IRenderUnit unit) =>
        _fillSlotByUnit.TryGetValue(unit, out var fill)
            ? FirstIn(fill.Arena.SegmentRange(flush.SegId), fill.Slot, 1) >= 0
            : unit is GeometryRenderUnit { FillInstanced: true };

    // Cuts the batch before the first draw of a later rank, no bytes moving: the later half becomes the next op.
    private bool CutAtRank(int index, long rank)
    {
        var op = _ops[index];

        // An instanced flush marks the coverage of all its shapes with one mark: it has no halves.
        if (op.Kind != RenderOpKind.Segment) return false;

        var arena = ArenaOf(op.Batch);
        var range = arena.SegmentRange(op.SegId);
        for (var i = FirstGroupAfter(rank); i < _groups.Count && _groups[i].Order <= op.Order; i++)
        {
            var group = _groups[i];
            if (_clonedWhenRecorded.Contains(group)) return false;

            // The slots of a segment are in the order of the ranks, so the first control found begins the later half.
            var cut = FirstSlotIn(group, arena, range);
            if (cut < 0) continue;

            var later = arena.SplitSegment(op.SegId, cut);
            if (later < 0) return false;

            LayerProbe.Splits++;
            if (_matSegNode.TryGetValue(op.SegId, out var node) && ReferenceEquals(arena, _materialBatch))
            {
                _matSegNode[later] = node;
            }

            var second = op;
            second.SegId = later;
            second.OrderFirst = group.Order;
            op.Order = rank;
            _ops[index] = op;
            _ops.Insert(index + 1, second);
            NoteOpInserted(index + 1);
            return true;
        }

        return false;
    }

    // The control's first slot in this range of the arena, or -1: by its runs, or for a family that notes none by the
    // records of its units.
    private int FirstSlotIn(ControlGroup group, BatchArena arena, (int First, int Count) range)
    {
        var first = FirstRunIn(group, arena, range);
        if (first >= 0) return first;

        foreach (var unit in group.Units)
        {
            first = Earlier(first, FirstRecordIn(unit, arena, range));
        }

        return first;
    }

    private int FirstRunIn(ControlGroup group, BatchArena arena, (int First, int Count) range)
    {
        var first = -1;
        if (group.WalkVersion != _walkVersion) return first;

        if (ReferenceEquals(group.Arena, arena))
        {
            foreach (var run in group.Runs) first = Earlier(first, FirstIn(range, run.First, run.Count));
        }

        foreach (var run in group.OtherRuns)
        {
            if (ReferenceEquals(run.Arena, arena)) first = Earlier(first, FirstIn(range, run.First, run.Count));
        }

        return first;
    }

    private int FirstRecordIn(IRenderUnit unit, BatchArena arena, (int First, int Count) range)
    {
        if (IsBands(arena))
        {
            return _haloRunsByUnit.TryGetValue(unit, out var bands) ? FirstBandIn(bands, arena, range) : -1;
        }

        if (ReferenceEquals(arena, _strokeBatch))
        {
            return _strokeRunByUnit.TryGetValue(unit, out var stroke) ? FirstIn(range, stroke.First, stroke.Count) : -1;
        }

        return _sdfSlotByUnit.TryGetValue(unit, out var sdf) && ReferenceEquals(ArenaOfKind(sdf.Kind), arena)
            ? FirstIn(range, sdf.Slot, 1)
            : -1;
    }

    private int FirstBandIn(in HaloRuns bands, BatchArena arena, (int First, int Count) range)
    {
        if (ReferenceEquals(arena, _haloLivingUnder)) return FirstIn(range, bands.LivingUnder, 1);
        if (ReferenceEquals(arena, _haloLivingOver)) return FirstIn(range, bands.LivingOver, 1);
        if (ReferenceEquals(arena, _haloOver)) return FirstIn(range, bands.OverFirst, bands.OverCount);

        return Earlier(FirstIn(range, bands.UnderFirst, bands.UnderCount),
            FirstIn(range, bands.ShadowFirst, bands.ShadowCount));
    }

    // The first slot the two have in common, or -1: a run goes on across a flush, so it may begin before the range.
    private static int FirstIn((int First, int Count) range, int first, int count)
    {
        var common = Math.Max(first, range.First);
        return common < Math.Min(first + count, range.First + range.Count) ? common : -1;
    }

    private static int Earlier(int slot, int other) => slot < 0 || other >= 0 && other < slot ? other : slot;

    private bool IsBands(BatchArena arena) =>
        ReferenceEquals(arena, _haloUnder) || ReferenceEquals(arena, _haloOver) ||
        ReferenceEquals(arena, _haloLivingUnder) || ReferenceEquals(arena, _haloLivingOver);

    // Where the unit draws in this batch, measured as the walk measures it when it decides what must wait for a flush.
    // No arena stands for a flush of the instanced fills.
    private Rect BoundsIn(BatchArena arena, IRenderUnit unit)
    {
        var world = World(unit.Component);
        if (arena == null) return DirectBounds(unit, world);
        if (ReferenceEquals(arena, _strokeBatch) && StrokeBatchCollector.StrokeOf(unit) is { } stroke)
        {
            return StrokeBounds(unit, stroke, world);
        }

        var bounds = LogicalBounds(unit.Component, world);
        return IsBands(arena)
            ? bounds.Inflate(Math.Max(HaloRectCollector.MaxReach(unit.RenderData.Halo),
                HaloLivingCollector.MaxReach(unit.RenderData.LivingHalo)))
            : bounds;
    }

    // A copy is drawn for each clone, and a splice draws one: only a walk draws a newcomer inside a cloned control.
    private bool InsideACloned(ControlGroup group)
    {
        for (var at = group.Component; at != null; at = ApplySnap(at).RenderParent)
        {
            if (_groupById.TryGetValue(at.RenderId, out var owner) && _clonedWhenRecorded.Contains(owner)) return true;
        }

        return false;
    }

    private Rect BoundsOf(GroupPatch patch)
    {
        var bounds = patch.Bounds;
        if (patch.Arena.OpKind == RenderOpKind.InstancedFlush)
        {
            foreach (var unit in patch.Group.Units)
            {
                bounds = Union(bounds, DirectBounds(unit, World(unit.Component)));
            }
        }

        return bounds.IsEmpty ? Everywhere : bounds;
    }
}
