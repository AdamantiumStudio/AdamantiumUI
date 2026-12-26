using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Adamantium.UI.Core;

namespace Adamantium.UI.Rendering.Retained;

/// <summary>Where a pending group's shapes will be drawn in its flush: each shape's box and its place in the flush's
/// order, filed under the cells of the window it covers, so a question about one spot reads only the shapes near it.
/// </summary>
internal sealed class DrawOrderGrid
{
    private const double CellSize = 16;
    private const double Reach = 30000 * CellSize;

    // A shape over more cells than this is stored apart and asked about by its box alone.
    private const int MostCellsPerShape = 64;

    // Each cell's first shape, stamped with the group it belongs to: a new group needs no clearing.
    private readonly Dictionary<int, long> _firstByCell = new();
    private readonly List<DrawnArea> _filed = new();
    private readonly List<DrawnArea> _large = new();
    private PendingArea _union;
    private int _latest = -1;
    private int _group;

    /// <summary>Note a shape the flush will draw at <paramref name="order"/>.</summary>
    public void Note(int order, Rect bounds)
    {
        bounds = Bounded(bounds);
        if (order > _latest) _latest = order;
        _union.Add(bounds);
        if (!CellsOf(bounds, out var left, out var top, out var right, out var bottom))
        {
            _large.Add(new DrawnArea(bounds, order, -1));
            return;
        }

        for (var y = top; y <= bottom; y++)
        {
            for (var x = left; x <= right; x++)
            {
                ref var first = ref CollectionsMarshal.GetValueRefOrAddDefault(_firstByCell, CellKey(x, y), out var existed);
                var next = existed && (int)(first >> 32) == _group ? (int)first : -1;
                first = (long)_group << 32 | (uint)_filed.Count;
                _filed.Add(new DrawnArea(bounds, order, next));
            }
        }
    }

    /// <summary>Does a shape noted for a later place than <paramref name="order"/> overlap these bounds?</summary>
    public bool HasLaterOver(int order, Rect bounds)
    {
        bounds = Bounded(bounds);
        if (_latest <= order || !_union.Overlaps(bounds)) return false;

        foreach (var area in _large)
        {
            if (area.Order > order && Overlap(area.Bounds, bounds)) return true;
        }

        if (!CellsOf(bounds, out var left, out var top, out var right, out var bottom))
        {
            // Too large to ask cell by cell: every filed shape is asked once.
            foreach (var area in _filed)
            {
                if (area.Order > order && Overlap(area.Bounds, bounds)) return true;
            }

            return false;
        }

        for (var y = top; y <= bottom; y++)
        {
            for (var x = left; x <= right; x++)
            {
                if (!_firstByCell.TryGetValue(CellKey(x, y), out var first) || (int)(first >> 32) != _group) continue;

                for (var at = (int)first; at >= 0; at = _filed[at].Next)
                {
                    var area = _filed[at];
                    if (area.Order > order && Overlap(area.Bounds, bounds)) return true;
                }
            }
        }

        return false;
    }

    /// <summary>The group is drawn: nothing it noted is pending any more.</summary>
    public void Clear()
    {
        _group++;
        _filed.Clear();
        _large.Clear();
        _union = default;
        _latest = -1;
    }

    /// <summary>A new frame: the cells of the last one are let go of as well.</summary>
    public void Reset()
    {
        Clear();
        _firstByCell.Clear();
    }

    // A box with an edge that is no number lies anywhere: taken for everywhere, it costs a flush, never the order.
    private static Rect Bounded(Rect bounds) =>
        double.IsFinite(bounds.X) && double.IsFinite(bounds.Y) && double.IsFinite(bounds.Right) && double.IsFinite(bounds.Bottom)
            ? bounds
            : new Rect(-Reach, -Reach, 2 * Reach, 2 * Reach);

    private static bool CellsOf(Rect bounds, out int left, out int top, out int right, out int bottom)
    {
        left = CellOf(bounds.X);
        top = CellOf(bounds.Y);
        right = CellOf(bounds.Right);
        bottom = CellOf(bounds.Bottom);
        return (long)(right - left + 1) * (bottom - top + 1) <= MostCellsPerShape;
    }

    private static int CellOf(double at) => (int)Math.Floor(Math.Clamp(at, -Reach, Reach) / CellSize);

    private static int CellKey(int x, int y) => y << 16 | (x & 0xFFFF);

    private static bool Overlap(Rect a, Rect b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;
}
