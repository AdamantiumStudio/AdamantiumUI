using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.MVVM;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>A trail of ink with a width and a color. Points are float offsets from the stroke's origin, precise at any
/// distance and moved by one field.</summary>
public partial class StrokeItem : AdamantiumViewModel, ICanvasItem, ICanvasTransformed
{
    private readonly List<StrokePoint> _points = new();
    private Vector2F _min = new(float.MaxValue, float.MaxValue);
    private Vector2F _max = new(float.MinValue, float.MinValue);

    // The stroke's points in its drawing's own units, and the parameter block that carries them to the ink pass. Both
    // are reused and re-pointed rather than made per frame - a stroke being drawn hands the same array over every frame
    // and simply says a higher count.
    private Vector2F[] _local;
    private float[] _widths;
    private readonly InkBrush _ink = new();

    public StrokeItem(Vector2<double> origin, Brush brush, double thickness)
    {
        Origin = origin;
        Brush = brush;
        Thickness = thickness;
    }

    /// <summary>A second stroke just like this one - the same ink, laid down through the same door the pen uses, so a
    /// copy is put together exactly the way the original was.</summary>
    public ICanvasItem Copy()
    {
        var copy = new StrokeItem(Origin, Brush?.Copy(), Thickness)
        {
            Transform = Transform, Name = Name, Comment = Comment
        };
        foreach (var point in _points) copy.Add(new Vector2<double>(Origin.X + point.At.X, Origin.Y + point.At.Y), point.Pressure);

        return copy;
    }

    /// <summary>The short name a person gave it; empty for none. See <see cref="ICanvasItem.Name"/>.</summary>
    [Bindable, Affects(nameof(Title))]
    public partial string Name { get; set; }

    /// <summary>A longer note about it, shown apart from the name; empty for none.</summary>
    [Bindable]
    public partial string Comment { get; set; }

    /// <summary>Its name, for a list of what is on the plane.</summary>
    public string Title => Name ?? string.Empty;

    /// <summary>How it is turned and leaned, about the middle of its own box. <see cref="Bounds"/> stays the box of the
    /// stroke unturned, as a shape's does.</summary>
    public CanvasTransform Transform { get; set; } = CanvasTransform.None;

    /// <summary>The middle of its box, which it is turned about.</summary>
    public Vector2<double> Pivot
    {
        get
        {
            var box = Bounds;
            return new Vector2<double>(box.X + box.Width / 2, box.Y + box.Height / 2);
        }
    }

    /// <summary>Where the stroke's own coordinates start, in the world.</summary>
    [Bindable, Affects(nameof(X), nameof(Y), nameof(Bounds))]
    public partial Vector2<double> Origin { get; set; }

    public Brush Brush { get; set; }

    /// <summary>The color of the ink - the stroke's brush, when it is a plain one.</summary>
    public Color? Paint => (Brush as SolidColorBrush)?.Color;

    public void PaintWith(Color color) => Brush = new SolidColorBrush(color);

    /// <summary>How wide the ink is, in WORLD units - so it grows with the zoom, the way ink on paper does. What must
    /// NOT scale is the grid and the handles; those are stated in screen pixels.</summary>
    [Bindable, Affects(nameof(X), nameof(Y), nameof(Width), nameof(Height), nameof(Bounds))]
    public partial double Thickness { get; set; }

    public IReadOnlyList<StrokePoint> Points => _points;

    /// <summary>Where it is and how big, one number at a time - what an inspector line binds to, since a box cannot be
    /// written half at a time. Said in terms of <see cref="Bounds"/>, <see cref="Move"/> and <see cref="Resize"/>, so
    /// it is the same four lines for every kind of item and a new kind can copy them.</summary>
    public double X
    {
        get => Bounds.X;
        set => Move(new Vector2<double>(value - Bounds.X, 0));
    }

    public double Y
    {
        get => Bounds.Y;
        set => Move(new Vector2<double>(0, value - Bounds.Y));
    }

    public double Width
    {
        get => Bounds.Width;
        set => Resize(new Rect(Bounds.X, Bounds.Y, Math.Max(1e-9, value), Bounds.Height));
    }

    public double Height
    {
        get => Bounds.Height;
        set => Resize(new Rect(Bounds.X, Bounds.Y, Bounds.Width, Math.Max(1e-9, value)));
    }

    /// <summary>How long the stroke is, because one stroke looks like another in a list and the count is the only
    /// thing that tells them apart at a glance.</summary>
    public int? Parts => _points.Count;


    /// <summary>Where it stands in paint order - stamped by the scene. See ICanvasItem.Order.</summary>
    public int Order { get; set; }

    public Rect Bounds
    {
        get
        {
            if (_points.Count == 0) return new Rect(Origin.X, Origin.Y, 0, 0);

            var half = Thickness / 2;
            return new Rect(Origin.X + _min.X - half, Origin.Y + _min.Y - half,
                _max.X - _min.X + Thickness, _max.Y - _min.Y + Thickness);
        }
    }

    /// <summary>Adds a point, in WORLD coordinates - the stroke works out the offset itself, so nothing outside it has
    /// to know that it keeps its points relative to anything.</summary>
    public void Add(Vector2<double> world, float pressure = 1f) =>
        Append(new Vector2F((float)(world.X - Origin.X), (float)(world.Y - Origin.Y)), pressure);

    /// <summary>Moves the LAST point, in WORLD coordinates. This is what a line drawn point to point needs: between two
    /// clicks there is one vertex that follows the pointer, and it is moved rather than recorded - otherwise everywhere
    /// the pointer passed on the way would end up in the stroke.</summary>
    public void MoveLast(Vector2<double> world)
    {
        if (_points.Count == 0) return;

        var was = Bounds;
        _points[^1] = new StrokePoint(new Vector2F((float)(world.X - Origin.X), (float)(world.Y - Origin.Y)),
            _points[^1].Pressure);

        Rebuild();
        RaiseBoxIfMoved(was);
    }

    /// <summary>Moves the whole stroke. ONE field: the points are offsets from the origin, which is the reason they are
    /// stored that way.</summary>
    public void Move(Vector2<double> worldDelta) => Origin += worldDelta;

    /// <summary>Scales the stroke into a new box, ink and all - a stroke made twice the size is drawn with a pen twice
    /// as wide, which is what happens to a drawing that is enlarged.</summary>
    public void Resize(Rect world)
    {
        if (_points.Count == 0 || world.Width <= 0 || world.Height <= 0) return;

        var from = Bounds;
        if (from.Width <= 0 || from.Height <= 0) return;

        // The thickness first, from how much the whole box changed - then the box the POINTS have to land in is the
        // wanted one minus that new thickness. Done the other way round the ink would be scaled by a box it had already
        // changed, and every resize would drift by half a nib.
        var thickness = Thickness * (world.Width / from.Width + world.Height / from.Height) / 2;

        var half = thickness / 2;
        var inner = new Rect(from.X + half, from.Y + half,
            Math.Max(0, from.Width - thickness), Math.Max(0, from.Height - thickness));
        var target = new Rect(world.X + half, world.Y + half,
            Math.Max(0, world.Width - thickness), Math.Max(0, world.Height - thickness));

        // A stroke with no extent in one direction - a horizontal line - has nothing to scale there, only somewhere to
        // be put. Scaling it by a ratio of zeroes would send every point to NaN.
        var sx = inner.Width > 1e-9 ? target.Width / inner.Width : 0;
        var sy = inner.Height > 1e-9 ? target.Height / inner.Height : 0;

        for (var i = 0; i < _points.Count; i++)
        {
            var at = _points[i].At;
            var x = inner.Width > 1e-9 ? target.X + (Origin.X + at.X - inner.X) * sx : target.X;
            var y = inner.Height > 1e-9 ? target.Y + (Origin.Y + at.Y - inner.Y) * sy : target.Y;

            _points[i] = new StrokePoint(new Vector2F((float)(x - Origin.X), (float)(y - Origin.Y)),
                _points[i].Pressure);
        }

        Rebuild();

        if (Thickness.Equals(thickness)) RaiseBoxIfMoved(from);
        else Thickness = thickness;
    }

    /// <summary>Rubs a round hole in the stroke, cutting at the circle's crossings, and returns the pieces left (none, one or
    /// two). The pieces of a turned stroke stand where it was drawn, the turn laid into their points.</summary>
    /// <returns>Whether anything was rubbed out at all.</returns>
    public bool Erase(Vector2<double> center, double radius, List<StrokeItem> pieces)
    {
        if (_points.Count == 0 || radius <= 0) return false;

        var turn = Transform;
        var pivot = Pivot;
        if (turn.IsSomething) center = turn.Undo(center, pivot);

        // Cut half the ink width further, so the pieces' round caps do not close the hole again.
        var reach = radius + Thickness / 2;

        var runs = new List<List<(Vector2<double> At, float Pressure)>>();
        List<(Vector2<double> At, float Pressure)> run = null;
        var cut = false;

        // A stroke of ONE point is a dot: it is either under the eraser or it is not. Its own reach is what makes it
        // visible, so that is what the eraser has to touch.
        if (_points.Count == 1)
        {
            if ((World(0) - center).Length() > reach) return false;

            cut = true;
        }

        for (var i = 1; i < _points.Count; i++)
        {
            var from = (At: World(i - 1), _points[i - 1].Pressure);
            var to = (At: World(i), _points[i].Pressure);

            // Where this segment is INSIDE the circle, as the piece [enter, leave] of its length. Nothing means the
            // whole segment survives.
            var inside = Inside(from.At, to.At, center, reach);
            if (inside == null)
            {
                run ??= [from];
                run.Add(to);
                continue;
            }

            cut = true;
            var (enter, leave) = inside.Value;

            // The part BEFORE the hole closes off the run that was being built.
            if (enter > 0)
            {
                run ??= [from];
                run.Add(Between(from, to, enter));
            }

            if (run is { Count: > 1 }) runs.Add(run);
            run = null;

            // ...and the part AFTER it opens a new one.
            if (leave < 1) run = [Between(from, to, leave), to];
        }

        if (run is { Count: > 1 }) runs.Add(run);
        if (!cut) return false;

        foreach (var rest in runs)
        {
            var start = turn.IsSomething ? turn.Apply(rest[0].At, pivot) : rest[0].At;
            var piece = new StrokeItem(start, Brush, Thickness);
            foreach (var point in rest) piece.Add(turn.IsSomething ? turn.Apply(point.At, pivot) : point.At, point.Pressure);

            pieces.Add(piece);
        }

        return true;
    }

    private static (Vector2<double> At, float Pressure) Between((Vector2<double> At, float Pressure) from, (Vector2<double> At, float Pressure) to,
        double t) => (At(from.At, to.At, t), from.Pressure + (to.Pressure - from.Pressure) * (float)t);

    // The piece of a segment that falls inside a circle, as a pair of fractions of its length, or nothing when none of
    // it does. Solving |A + t(B-A) - C| = R for t, and keeping only what lies on the segment itself.
    private static (double Enter, double Leave)? Inside(Vector2<double> from, Vector2<double> to, Vector2<double> center, double radius)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var a = dx * dx + dy * dy;

        // A segment of no length is a point: inside or out, with nothing to cut.
        if (a <= 1e-12)
            return (from - center).Length() <= radius ? (0.0, 1.0) : null;

        var fx = from.X - center.X;
        var fy = from.Y - center.Y;
        var b = 2 * (fx * dx + fy * dy);
        var c = fx * fx + fy * fy - radius * radius;

        var discriminant = b * b - 4 * a * c;
        if (discriminant <= 0) return null;

        var root = Math.Sqrt(discriminant);
        var enter = Math.Max(0, (-b - root) / (2 * a));
        var leave = Math.Min(1, (-b + root) / (2 * a));

        return enter >= leave ? null : (enter, leave);
    }

    private static Vector2<double> At(Vector2<double> from, Vector2<double> to, double t) =>
        new(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t);

    /// <summary>Drops the last point - the vertex that was still following the pointer when the line was finished.
    /// </summary>
    public void RemoveLast()
    {
        if (_points.Count == 0) return;

        var was = Bounds;
        _points.RemoveAt(_points.Count - 1);
        Rebuild();
        RaiseBoxIfMoved(was);
    }

    private void Append(Vector2F at, float pressure)
    {
        _points.Add(new StrokePoint(at, pressure));
        _min = new Vector2F(Math.Min(_min.X, at.X), Math.Min(_min.Y, at.Y));
        _max = new Vector2F(Math.Max(_max.X, at.X), Math.Max(_max.Y, at.Y));
    }

    // The box only ever GREW as points were appended, so a point that moves or leaves has to be measured again from
    // scratch: a box left from where the pointer used to be is a box that covers where the stroke no longer is.
    private void Rebuild()
    {
        _min = new Vector2F(float.MaxValue, float.MaxValue);
        _max = new Vector2F(float.MinValue, float.MinValue);

        foreach (var point in _points)
        {
            _min = new Vector2F(Math.Min(_min.X, point.At.X), Math.Min(_min.Y, point.At.Y));
            _max = new Vector2F(Math.Max(_max.X, point.At.X), Math.Max(_max.Y, point.At.Y));
        }
    }

    private void RaiseBoxIfMoved(Rect was)
    {
        if (!Bounds.Equals(was))
        {
            RaiseBox();
        }
    }

    private void RaiseBox()
    {
        RaisePropertyChanged(nameof(X));
        RaisePropertyChanged(nameof(Y));
        RaisePropertyChanged(nameof(Width));
        RaisePropertyChanged(nameof(Height));
        RaisePropertyChanged(nameof(Bounds));
    }


    /// <summary>On pen lift, replaces the points with a Catmull-Rom curve through them. <paramref name="tolerance"/> and
    /// <paramref name="step"/> are world units derived from what the eye resolves on screen.</summary>
    public void Smooth(double tolerance, double step)
    {
        if (_points.Count < 3) return;

        var eased = Ease(_points);
        var thinned = Simplify(eased, Math.Max(tolerance, 1e-6), Thickness / 2);
        var round = Round(thinned, Math.Max(step, 1e-6));

        _points.Clear();
        _min = new Vector2F(float.MaxValue, float.MaxValue);
        _max = new Vector2F(float.MinValue, float.MinValue);

        foreach (var point in round) Append(point.At, point.Pressure);
    }

    // LAST, and only now: a curve through what is left. Doing this to the raw points would keep every wobble and merely
    // round it - which is the whole reason the tremor is eased and the redundant points dropped FIRST. Here there is
    // nothing left to round but the shape itself, and a long segment gets more samples than a short one, so a straight
    // run stays two points.
    private static List<StrokePoint> Round(List<StrokePoint> source, double step)
    {
        if (source.Count < 3) return source;

        var result = new List<StrokePoint>(source.Count * 3);

        for (var i = 0; i < source.Count - 1; i++)
        {
            var p0 = source[Math.Max(i - 1, 0)].At;
            var p1 = source[i].At;
            var p2 = source[i + 1].At;
            var p3 = source[Math.Min(i + 2, source.Count - 1)].At;

            var length = Math.Sqrt((p2.X - p1.X) * (p2.X - p1.X) + (p2.Y - p1.Y) * (p2.Y - p1.Y));
            var samples = Math.Clamp((int)Math.Round(length / step), 1, 24);

            for (var s = 0; s < samples; s++)
            {
                var t = (float)s / samples;
                result.Add(new StrokePoint(CatmullRom(p0, p1, p2, p3, t),
                    source[i].Pressure + (source[i + 1].Pressure - source[i].Pressure) * t));
            }
        }

        result.Add(source[^1]);
        return result;
    }

    // Catmull-Rom: the curve passes THROUGH p1 and p2, bent by the points either side of them - so the finished stroke
    // still goes where the pen went.
    private static Vector2F CatmullRom(Vector2F p0, Vector2F p1, Vector2F p2, Vector2F p3, float t)
    {
        var t2 = t * t;
        var t3 = t2 * t;

        return new Vector2F(
            0.5f * (2 * p1.X + (-p0.X + p2.X) * t + (2 * p0.X - 5 * p1.X + 4 * p2.X - p3.X) * t2 +
                    (-p0.X + 3 * p1.X - 3 * p2.X + p3.X) * t3),
            0.5f * (2 * p1.Y + (-p0.Y + p2.Y) * t + (2 * p0.Y - 5 * p1.Y + 4 * p2.Y - p3.Y) * t2 +
                    (-p0.Y + 3 * p1.Y - 3 * p2.Y + p3.Y) * t3));
    }

    // TREMOR first: each point pulled toward the mean of its neighbors, twice. Not a curve through the points - a curve
    // through them keeps every wobble and merely rounds it. The ends stay exactly where the pen started and stopped.
    private static StrokePoint[] Ease(List<StrokePoint> source)
    {
        var current = source.ToArray();

        for (var pass = 0; pass < 2; pass++)
        {
            var next = (StrokePoint[])current.Clone();
            for (var i = 1; i < current.Length - 1; i++)
            {
                var a = current[i - 1].At;
                var b = current[i].At;
                var c = current[i + 1].At;

                next[i] = new StrokePoint(new Vector2F((a.X + 2 * b.X + c.X) * 0.25f, (a.Y + 2 * b.Y + c.Y) * 0.25f),
                    current[i].Pressure);
            }

            current = next;
        }

        return current;
    }

    // Then THIN: keep only the points the shape would miss. The furthest point from the line between the ends either
    // survives or the whole run between them is one straight piece - recursively, which is what keeps a corner sharp
    // while a gentle curve loses nine points in ten.
    private static List<StrokePoint> Simplify(StrokePoint[] source, double tolerance, double halfWidth)
    {
        var thinned = new List<StrokePoint> { source[0] };
        Walk(source, 0, source.Length - 1, tolerance, halfWidth, thinned);
        thinned.Add(source[^1]);

        return thinned;
    }

    private static void Walk(StrokePoint[] source, int first, int last, double tolerance, double halfWidth,
        List<StrokePoint> thinned)
    {
        if (last <= first + 1) return;

        var from = new Vector2<double>(source[first].At.X, source[first].At.Y);
        var to = new Vector2<double>(source[last].At.X, source[last].At.Y);

        var worst = 0.0;
        var at = first;

        for (var i = first + 1; i < last; i++)
        {
            var along = (double)(i - first) / (last - first);
            var pressure = source[first].Pressure + (source[last].Pressure - source[first].Pressure) * along;
            var distance = Math.Max(Distance(new Vector2<double>(source[i].At.X, source[i].At.Y), from, to),
                Math.Abs(source[i].Pressure - pressure) * halfWidth);
            if (distance <= worst) continue;

            worst = distance;
            at = i;
        }

        if (worst <= tolerance) return;

        Walk(source, first, at, tolerance, halfWidth, thinned);
        thinned.Add(source[at]);
        Walk(source, at, last, tolerance, halfWidth, thinned);
    }

    public bool HitTest(Vector2<double> world, double tolerance)
    {
        if (_points.Count == 0) return false;

        if (Transform.IsSomething) world = Transform.Undo(world, Pivot);

        var reach = tolerance + Thickness / 2;
        var local = new Vector2<double>(world.X - Origin.X, world.Y - Origin.Y);

        if (_points.Count == 1) return Distance(local, At(0), At(0)) <= reach;

        for (var i = 1; i < _points.Count; i++)
        {
            if (Distance(local, At(i - 1), At(i)) <= reach) return true;
        }

        return false;
    }

    /// <summary>Whether a world rectangle touches the ink itself - a loop drawn round other things touches nothing
    /// inside it. A turned stroke is asked with the rectangle turned back onto it.</summary>
    public bool Touches(Rect world)
    {
        if (_points.Count == 0) return false;

        if (Transform.IsSomething) return TouchesTurned(world);

        var grown = world.Inflate(Math.Max(Thickness, 0) / 2);
        if (_points.Count == 1) return grown.Contains(World(0));

        for (var i = 1; i < _points.Count; i++)
        {
            if (CanvasTouch.SegmentMeets(World(i - 1), World(i), grown)) return true;
        }

        return false;
    }

    private bool TouchesTurned(Rect world)
    {
        var quad = CanvasTouch.Corners(world);
        var pivot = Pivot;
        for (var corner = 0; corner < quad.Length; corner++) quad[corner] = Transform.Undo(quad[corner], pivot);

        var reach = Math.Max(Thickness, 0) / 2;
        if (_points.Count == 1) return CanvasTouch.CircleOverlap(quad, World(0), reach);

        for (var index = 1; index < _points.Count; index++)
        {
            if (CanvasTouch.ConvexOverlap(quad, CanvasTouch.Thick(World(index - 1), World(index), reach))) return true;
        }

        return false;
    }

    public void Render(CanvasDrawing drawing)
    {
        if (_points.Count == 0 || Brush == null) return;

        // ONE rectangle, and the ink pass turns it into a capsule per segment. What stood here built a path of
        // quadratic Beziers and stroked it, and that was wrong three times over - see the note at the top of
        // InkEffect.fx. The points are handed over in the drawing's own units, into a BORROWED array: a stroke being
        // drawn hands the same one over every frame and simply says a higher count.
        if (_local == null || _local.Length < _points.Count) Array.Resize(ref _local, Math.Max(64, _points.Count * 2));

        var pressed = false;
        for (var i = 0; i < _points.Count; i++)
        {
            var at = drawing.Local(World(i));
            _local[i] = new Vector2F((float)at.X, (float)at.Y);
            pressed |= _points[i].Pressure != 1f;
        }

        if (pressed)
        {
            if (_widths == null || _widths.Length < _local.Length) Array.Resize(ref _widths, _local.Length);
            for (var i = 0; i < _points.Count; i++)
            {
                _widths[i] = Math.Max(_points[i].Pressure, 0f);
            }
        }

        _ink.Points = _local;
        _ink.Widths = pressed ? _widths : null;
        _ink.Count = _points.Count;
        _ink.Color = ColorOf(Brush);
        _ink.Thickness = Thickness;

        // Never thinner than a pixel, however far the plane is zoomed out: ink should thin to a hair, not disappear.
        // The pass holds this, since only it knows the scale the placement shows.
        _ink.MinimumDeviceThickness = CanvasDrawing.Hairline;

        // The CONTENTS of the borrowed array just changed and its reference did not, so the paint has to be told - see
        // InkBrush.Revision. Without it a stroke stays baked as whatever it was when first recorded: a single dot.
        _ink.Revision++;

        // The rectangle is the stroke's own box: it is what the record measures overlap and clipping by, and the pass
        // places each capsule from the points rather than from it.
        drawing.Session.DrawRectangle(_ink, drawing.Local(Bounds), CornerRadius.Empty, null, drawing.Placement);
    }

    // What the ink pass paints with - a plain color, because a capsule is shaded by a color and not by a fill. A
    // gradient or a picture would say nothing about where the ink is, so anything else comes out as nothing rather than
    // being approximated into something nobody asked for.
    private static Color ColorOf(Brush brush) =>
        brush is SolidColorBrush solid ? solid.Color : new Color(0, 0, 0, 0);


    private Vector2<double> At(int index) => new(_points[index].At.X, _points[index].At.Y);

    private Vector2<double> World(int index) =>
        new(Origin.X + _points[index].At.X, Origin.Y + _points[index].At.Y);

    // Distance from a point to a segment. The degenerate case (both ends the same) falls out of the clamp, so a single
    // tap does not need a branch of its own.
    private static double Distance(Vector2<double> point, Vector2<double> from, Vector2<double> to)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var lengthSquared = dx * dx + dy * dy;

        var t = lengthSquared <= double.Epsilon
            ? 0
            : Math.Clamp(((point.X - from.X) * dx + (point.Y - from.Y) * dy) / lengthSquared, 0, 1);

        var px = point.X - (from.X + t * dx);
        var py = point.Y - (from.Y + t * dy);

        return Math.Sqrt(px * px + py * py);
    }
}
