using System;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.Shapes;

public class Path : Shape
{
    public static readonly AdamantiumProperty DataProperty =
        AdamantiumProperty.Register(nameof(Data), typeof(Geometry), typeof(Path),
            new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, DataChangedCallback));

    public static readonly AdamantiumProperty FillRuleProperty =
        AdamantiumProperty.Register(nameof(FillRule), typeof(FillRule), typeof(Path),
            new PropertyMetadata(FillRule.EvenOdd, PropertyMetadataOptions.AffectsRender, FillRuleChangedCallback));

    private static void DataChangedCallback(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is Path path)
        {
            if (e.NewValue is Geometry geometry)
            {
                geometry.ComponentUpdated += path.OnGeometryUpdated;
                var letGo = path.HangGeometry(geometry);
                path.Follow(DataProperty, () =>
                {
                    geometry.ComponentUpdated -= path.OnGeometryUpdated;
                    letGo?.Invoke();
                });
            }
            else
            {
                path.Follow(DataProperty, null);
            }

            path.ApplyFillRule(e.NewValue as Geometry);
        }
    }

    private Action HangGeometry(Geometry geometry)
    {
        var letGo = HangPart(geometry);
        foreach (var operand in geometry.Operands)
        {
            letGo += HangGeometry(operand);
        }

        return letGo;
    }

    private static void FillRuleChangedCallback(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is Path path) path.ApplyFillRule(path.Data);
    }

    // Push a FillRule given anyhow - code, markup, a style, a binding - into the geometry that actually carries it
    // (StreamGeometry from SVG Data, or a GeometryGroup); left at its default, the geometry's own rule stands.
    private void ApplyFillRule(Geometry geometry)
    {
        if (GetValueSource(FillRuleProperty) == ValuePriority.Default || geometry == null) return;

        switch (geometry)
        {
            case StreamGeometry stream: stream.FillRule = FillRule; break;
            case GeometryGroup group: group.FillRule = FillRule; break;
            default: return;
        }
        geometry.InvalidateGeometry();
    }

    private void OnGeometryUpdated(object sender, ComponentUpdatedEventArgs e)
    {
        InvalidateMeasure();
    }

    public Path()
    {
    }

    public Geometry Data
    {
        get => GetValue<Geometry>(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <summary>How the interior of <see cref="Data"/> is determined. Left unset it uses the rule the geometry
    /// already carries (a GeometryGroup's FillRule, or an SVG Data string's F0/F1 token); setting it explicitly
    /// overrides that.</summary>
    public FillRule FillRule
    {
        get => GetValue<FillRule>(FillRuleProperty);
        set => SetValue(FillRuleProperty, value);
    }

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        // No geometry: nothing taken - and no fit kept of the one before.
        if (Data == null) return MeasureStrokedGeometry(default, availableSize);
        Data.RecalculateBounds();
        // Use the mesh contours for the exact miter extent only if the geometry is already tessellated (e.g. by a
        // prior render). Forcing ProcessGeometry here is unsafe: a boolean CombinedGeometry yields an empty mesh at
        // measure time, which both collapses the size and (via the IsProcessed cache) would break its rendering. The
        // bbox floor from Data.Bounds always holds, so combined/group geometries size correctly without contours.
        var contours = Data.IsProcessed ? GetContours(Data.Mesh) : null;
        return MeasureStrokedGeometry(Data.Bounds, availableSize, contours);
    }

    protected override void OnRender(IDrawingContext context)
    {
        // No geometry -> nothing drawn (the geometry render unit dereferences the payload geometry, so none is given it -
        // a Path mid-edit in the live designer), and no clone kept of the one before.
        DrawStretched(context.ForControl(this), Fill, Data, GetPen());
    }

    // Tight hit test: point-in-geometry over the mesh contours (even-odd) for a filled path, plus proximity to a
    // contour edge for the stroke. Falls back to the bounding box only if the mesh isn't built yet. This excludes the
    // empty parts of the (often large) bounding box - e.g. between the teeth/inside the gaps of a combined geometry.
    public override bool HitTestCore(Vector2<double> localPoint)
    {
        // The mesh as drawn - under a Stretch, the clone's, fitted; laid out again and not drawn yet, the geometry's own
        // where it is built, its points fitted as they are now, else its box -: inside is where the fit puts it, the
        // stroke's distance measured where it is drawn.
        // A frozen mesh is drawn under the fit, its pen scaled with it: measured in its own coordinates, where the pen
        // has its thickness.
        var fitted = FittedClone(Data);
        var mesh = (fitted ?? Data)?.Mesh;
        var penScaled = Data is MeshGeometry { IsFrozen: true };
        var placed = fitted != null || penScaled;
        var point = penScaled ? Unstretched(localPoint) : localPoint;
        if (mesh?.Contours == null || mesh.Contours.Count == 0)
        {
            // Triangles with no outline - a mesh geometry given without its edge: in any one of them is in the fill.
            return mesh is { HasPoints: true }
                ? IsVisibleBrush(Fill) && InAnyTriangle(mesh, fitted != null ? localPoint : Unstretched(localPoint))
                : base.HitTestCore(localPoint);
        }

        var inside = false;
        var minDist = double.MaxValue;
        foreach (var contour in mesh.Contours)
        {
            var pts = contour.Points;
            if (pts == null || pts.Length < 2) continue;
            int n = pts.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                var pi = placed ? pts[i] : Stretched(pts[i]);
                var pj = placed ? pts[j] : Stretched(pts[j]);
                if (((pi.Y > point.Y) != (pj.Y > point.Y)) &&
                    (point.X < (pj.X - pi.X) * (point.Y - pi.Y) / (pj.Y - pi.Y) + pi.X))
                    inside = !inside;
                minDist = Math.Min(minDist, DistanceToSegment(point, pi, pj));
            }
        }

        if (IsVisibleBrush(Fill) && inside) return true;
        return IsVisibleBrush(Stroke) && minDist <= StrokeThickness / 2.0 + 1.0;
    }

    private static bool InAnyTriangle(Adamantium.Graphics.Core.Models.Mesh mesh, Vector2<double> p)
    {
        var points = mesh.Points;
        var indices = mesh.HasIndices ? mesh.Indices : null;
        var corners = indices?.Length ?? points.Length;
        for (var t = 0; t + 2 < corners; t += 3)
        {
            var a = points[indices?[t] ?? t];
            var b = points[indices?[t + 1] ?? t + 1];
            var c = points[indices?[t + 2] ?? t + 2];
            var ab = (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
            var bc = (c.X - b.X) * (p.Y - b.Y) - (c.Y - b.Y) * (p.X - b.X);
            var ca = (a.X - c.X) * (p.Y - c.Y) - (a.Y - c.Y) * (p.X - c.X);
            if ((ab >= 0 && bc >= 0 && ca >= 0) || (ab <= 0 && bc <= 0 && ca <= 0))
            {
                return true;
            }
        }

        return false;
    }
}