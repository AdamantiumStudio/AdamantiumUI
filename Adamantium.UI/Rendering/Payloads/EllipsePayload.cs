using System;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Rendering.Payloads;

public class EllipsePayload(
    Brush brush,
    Rect destinationRect,
    double startAngle,
    double sweepAngle,
    EllipseType ellipseType,
    Pen pen)
    : IEquatable<EllipsePayload>, IRenderCachePolicy, IPlacedPayload
{
    /// <summary>Where a placed fill sits on top of the element's world; identity for every other draw.</summary>
    public Matrix4x4F LocalTransform { get; private set; } = Matrix4x4F.Identity;

    /// <summary>The placement the fill moves with, or null.</summary>
    public Placement Placement { get; private set; }

    public long PlacedVersion { get; private set; }

    void IPlacedPayload.PlaceBy(Placement placement)
    {
        Placement = placement;
        LocalTransform = placement.Matrix;
        PlacedVersion = placement.Version;
    }

    // The LIVE brush, read through its immutable snapshot - see RectanglePayload.
    private readonly Brush _brush = brush?.ForRendering();

    public Brush Brush => _brush?.Snapshot;

    // Live brush by REFERENCE ONLY, for the compositor's brush->units index - see RectanglePayload.LiveBrush.
    internal Brush LiveBrush => _brush;

    public Rect DestinationRect { get; } = destinationRect;

    /// <summary>The part of the ellipse drawn, its angles taken round the turn - the one statement of them every way of
    /// drawing it reads.</summary>
    public ArcSpan Span { get; } = new(startAngle, sweepAngle);

    /// <summary>Where the arc starts, in [0, 360).</summary>
    public Double StartAngle => Span.Start;

    /// <summary>How far it goes, in [-360, 360]: negative counterclockwise.</summary>
    public Double SweepAngle => Span.Sweep;

    /// <summary>Whether the whole ellipse is drawn - its start nothing to it.</summary>
    public bool IsWhole => Span.IsWhole;

    public EllipseType EllipseType { get; } = ellipseType;

    // A COPY, taken on the record thread - the caller keeps editing its own pen (caps, join, dash array are all
    // reachable) while the applier reads those very fields to build the stroke. Same fix as GeometryPayload.
    public Pen Pen { get; } = pen?.CloneForRendering();

    /// <summary>Ring thickness in DIPs, inward from the outline (0 = solid); makes an annulus a shape, leaving the pen
    /// free.</summary>
    public Double RingThickness { get; init; }

    public bool HasRing => RingThickness > 0;

    public FigurePart Part { get; init; }

    internal bool IsOutlineAlone => Part is FigurePart.Outline or FigurePart.OutlineOverFill;

    internal Brush BodyBrush => IsOutlineAlone ? null : _brush;

    public bool RequiresBufferRebuild(IRenderCachePolicy newState)
    {
        if (newState is not EllipsePayload payload) return true;

        return StartAngle != payload.StartAngle ||
               SweepAngle != payload.SweepAngle ||
               EllipseType != payload.EllipseType ||
               DestinationRect != payload.DestinationRect ||
               RingThickness != payload.RingThickness;
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(StartAngle, SweepAngle, EllipseType, DestinationRect, Pen, RingThickness, Placement,
            Part);
    }

    public bool Equals(EllipsePayload other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        return Equals(DestinationRect, other.DestinationRect) && Equals(Brush, other.Brush) &&
               StartAngle.Equals(other.StartAngle) && SweepAngle.Equals(other.SweepAngle) &&
               EllipseType == other.EllipseType && Equals(Pen, other.Pen) &&
               RingThickness.Equals(other.RingThickness) && Part == other.Part &&
               ReferenceEquals(Placement, other.Placement);
    }

    public override bool Equals(object obj)
    {
        if (obj is null) return false;
        if (ReferenceEquals(this, obj)) return true;
        if (obj.GetType() != GetType()) return false;
        return Equals((EllipsePayload)obj);
    }
}