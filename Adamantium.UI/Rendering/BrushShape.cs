using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Core;
using Adamantium.UI.Rendering.Payloads;

namespace Adamantium.UI.Rendering;

// The shape (rounded rect, ellipse, polygon) a brush batch fills, shared with the shader's BrushShapeDistance. It rides
// in the corner-radius fields: a negative sentinel for non-rects, and their own numbers in the radii.
internal readonly record struct BrushShape(BrushShapeKind Kind, Vector4F Numbers)
{
    public static readonly BrushShape Rect = new(BrushShapeKind.RoundedRect, Vector4F.Zero);

    public static BrushShape Ellipse(EllipsePayload payload, float scale) =>
        new(BrushShapeKind.Ellipse, EllipseBatchCollector.BakeCut(payload, scale));

    public static BrushShape Polygon(RegularPolygonPayload payload, float scale) =>
        new(BrushShapeKind.Polygon, RegularPolygonCollector.ShapeNumbers(payload, scale));

    /// <summary>What goes into the record's corner-radius slot: a rect passes the largest of its own radii, the other
    /// two a sentinel the pixel shader reads as "not a rect".</summary>
    public float RadiusFlag(Vector4F radii) => Kind switch
    {
        BrushShapeKind.Ellipse => -1f,
        BrushShapeKind.Polygon => -2f,
        _ => RectBatchCollector.MaxOf(radii)
    };

    /// <summary>The length of the outline a pen's dashes are fitted to.</summary>
    public double ContourLength(Rect box, CornerRadius corners) => Kind switch
    {
        BrushShapeKind.Ellipse => EllipseBatchCollector.EllipsePerimeter(box.Width / 2.0, box.Height / 2.0),
        BrushShapeKind.Polygon => RegularPolygonCollector.PolygonPerimeter(box, (int)Numbers.X, Numbers.Y),
        _ => RectBatchCollector.RoundedRectPerimeter(box, corners)
    };

    /// <summary>What goes into the record's four corner radii: a rect's radii, or another shape's numbers.</summary>
    public Vector4F RadiiFor(Vector4F rectRadii) => Kind == BrushShapeKind.RoundedRect ? rectRadii : Numbers;
}
