using System.Collections.Generic;
using System;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.FX;
using Adamantium.UI.Rendering.Payloads;

namespace Adamantium.UI.Rendering;

// Procedural pattern and noise rounded-rect fills in one instanced draw, for PatternBrush and NoiseBrush.
internal sealed class PatternRectCollector : BrushSdfCollector<PatternRectItem>
{
    /// <summary>What the cache's instance's flow clocks read for the frame being drawn.</summary>
    internal FlowTimes Times { get; init; }

    public override bool ReadsFadeSlot => true;

    public static bool Enabled = true;

    public PatternRectCollector() : base(512) { }

    protected override EffectParameter GetInstances(BrushEffect effect) => effect.PatternRects;

    // One kind per segment: each kind is its own pass (BrushEffect.fx, techniques Pattern and Noise).
    private int _kind;
    private readonly List<int> _segKinds = new();

    protected override void OnBeginFrame(IGraphicsDevice device)
    {
        base.OnBeginFrame(device);
        _segKinds.Clear();
    }

    protected override void OnSegmentRecorded(int index)
    {
        while (_segKinds.Count <= index) _segKinds.Add(0);
        _segKinds[index] = _kind;
    }

    protected override void OnSegmentInserted(int index)
    {
        while (_segKinds.Count < index) _segKinds.Add(0);
        _segKinds.Insert(index, index > 0 ? _segKinds[index - 1] : 0);
    }

    protected override void BindSegment(int index) => _kind = _segKinds[index];

    // A flowing noise carries its animate flag in the sign of its octaves; a pattern's pack means something else there.
    protected override bool Moves(int first, int count)
    {
        foreach (ref readonly var item in Items.AsSpan(first, count))
        {
            if (item.Params.Y >= PatternBrushRecord.NoiseBase && item.Noise.X < 0f) return true;
        }

        return false;
    }

    /// <summary>Still the pending segment's kind? A change flushes the batch - the caller asks this before adding,
    /// mirroring TextureBatchCollector.SameTexture.</summary>
    public bool SameKind(int kind) => !Active || _kind == kind;

    /// <summary>The kind this brush bakes as, for the caller's SameKind check. -1 = not a procedural brush at all.</summary>
    public static int KindOf(Brush brush) =>
        PatternBrushRecord.TryDescribe(brush, out var record) ? record.Type : -1;

    // Pattern kinds and noise kinds share one record and one vertex stage, so they differ only in which pass runs.
    // Anything unrecognized falls back to the checkerboard pass rather than drawing nothing: a new PatternType that
    // nobody wired up should look wrong, not vanish.
    protected override IEffectPass DrawPass => _kind switch
    {
        // Patterns 0..N, noise in its own hundred (PatternBrushRecord.NoiseBase) - two ranges, not one interleaved list.
        1 => Effect.PatternStripesSdfPass,
        2 => Effect.PatternDotsSdfPass,
        3 => Effect.PatternGridSdfPass,
        4 => Effect.PatternHexagonSdfPass,
        5 => Effect.PatternHatchSdfPass,
        6 => Effect.PatternWeaveSdfPass,

        100 => Effect.NoiseSimplexSdfPass,
        101 => Effect.NoisePerlinSdfPass,
        102 => Effect.NoiseValueSdfPass,
        103 => Effect.NoiseWorleySdfPass,
        104 => Effect.NoiseRidgedSdfPass,
        105 => Effect.NoiseTurbulenceSdfPass,
        106 => Effect.NoiseVoronoiSdfPass,
        107 => Effect.NoiseCombustibleSdfPass,
        108 => Effect.NoiseCircuitSdfPass,
        _ => Effect.PatternCheckerboardSdfPass
    };

    // Feed the shared noise-flow clock to the shader before drawing (an animated NoiseBrush reads Time to orbit its Worley
    // feature points; a static pattern/noise ignores it). NoiseClock advances only while an animating noise brush is live,
    // so Time is 0 otherwise. Same hook the fractal pass uses.
    protected override void DrawSegment(IGraphicsDevice device, Buffer<PatternRectItem> buffer, uint count, uint firstInstance, Matrix4x4F projection)
    {
        if (!EnsureEffectForDraw(device)) return;
        Effect.Time.SetValue((float)(Times?.Noise ?? 0));
        base.DrawSegment(device, buffer, count, firstInstance, projection);
    }

    // Batchable = a PROCEDURAL fill (PatternBrush or NoiseBrush - both bake into this pass), a batchable pen (none or a
    // solid stroke the SDF shader draws). The four corners are independent - each rides in the record. Mirrors GradientRectCollector.CanBatch.
    /// <summary>THE one statement of what this batch draws - the render unit asks THIS, never its own copy.</summary>
    public static bool WantsBatch(RectanglePayload p)
    {
        if (!Enabled)
        {
            return false;
        }
        if (p.Brush is not (PatternBrush or NoiseBrush))
        {
            return false;
        }
        return RectBatchCollector.CarriesPen(p.Pen, p.IsOutlineAlone);
    }

    public bool CanBatch(RectanglePayload p) => WantsBatch(p);

    // Bake one pattern rounded-rect fill. False only if it can't be baked (rotated/sheared world or a GPU-buffer overflow
    // this frame) - the caller draws it per-unit (pattern per-unit not yet supported; the demo stays axis-aligned).
    public bool TryAdd(RectanglePayload p, Matrix4x4F world, double opacity, Rectangle<int> scissor, Rect logicalBounds, int transformSlot = 0, int fadeSlot = -1, int clipSlot = -1)
    {
        EnsureCpuCapacity(Count + 1);
        if (Count + 1 > GpuCapacity)
        {
            return false;
        }
        if (!BakeItem(p, world, opacity, transformSlot, fadeSlot, clipSlot, out var item))
        {
            return false;
        }
        _kind = (int)item.Params.Y;   // the pass this segment draws with; the caller has already flushed on a change
        Items[Count++] = item;
        MarkPending(scissor, logicalBounds);
        return true;
    }

    // POLYGON variant: a regular polygon with a procedural fill batches into the SAME pass. The shape stays a distance
    // field - one instanced draw, self-anti-aliased - and only the source of the color differs.
    /// <summary>THE one statement for the polygon form - the render unit asks THIS, never its own copy.</summary>
    public static bool WantsBatchPolygon(RegularPolygonPayload p)
    {
        if (!Enabled) return false;
        if (p.Brush is not (PatternBrush or NoiseBrush)) return false;
        if (!RectBatchCollector.CarriesPen(p.Pen, p.IsOutlineAlone)) return false;
        return !RegularPolygonCollector.NeedsArcLength(p.Pen);
    }

    public bool CanBatchPolygon(RegularPolygonPayload p) => WantsBatchPolygon(p);

    public bool TryAddPolygon(RegularPolygonPayload p, Matrix4x4F world, double opacity, Rectangle<int> scissor, Rect logicalBounds, int transformSlot = 0, int fadeSlot = -1, int clipSlot = -1)
    {
        EnsureCpuCapacity(Count + 1);
        if (Count + 1 > GpuCapacity) return false;
        if (!BakePolygonItem(p, world, opacity, transformSlot, fadeSlot, clipSlot, out var item))
        {
            return false;
        }
        _kind = (int)item.Params.Y;   // the pass this segment draws with; the caller has already flushed on a change
        Items[Count++] = item;
        MarkPending(scissor, logicalBounds);
        return true;
    }

    // Bake a procedural rounded-rect fill (thin wrapper over the shared core).
    public static bool BakeItem(RectanglePayload p, Matrix4x4F world, double opacity, int transformSlot, int fadeSlot, int clipSlot, out PatternRectItem item)
    {
        if (!BakeItemCore(p.Brush, p.DestinationRect, p.CornerRadius, BrushShape.Rect, p.Pen, p.IsOutlineAlone, world,
                opacity, transformSlot, fadeSlot, clipSlot, out item))
        {
            return false;
        }

        var stroke = item.StrokeColor.ToVector4();
        item.Inset = RectBatchCollector.BakeBorder(p, opacity, world.M11, world.M22, ref stroke);
        item.StrokeColor = new Color(stroke);
        return true;
    }

    /// <summary>The same bake for the ELLIPSE and POLYGON carriers - what the move path needs to rewrite a record in
    /// place. The shape is a flag in the record, so all three go into the same batch; only the flag differs.</summary>
    public static bool BakeEllipseItem(EllipsePayload p, Matrix4x4F world, double opacity, int transformSlot, int fadeSlot, int clipSlot, out PatternRectItem item)
        => BakeItemCore(p.Brush, p.DestinationRect, ProceduralGeometry.CornerRadius.Empty,
            BrushShape.Ellipse(p, (float)world.M11), p.Pen, p.IsOutlineAlone, world, opacity, transformSlot, fadeSlot,
            clipSlot, out item);

    /// <inheritdoc cref="BakeEllipseItem"/>
    public static bool BakePolygonItem(RegularPolygonPayload p, Matrix4x4F world, double opacity, int transformSlot, int fadeSlot, int clipSlot, out PatternRectItem item)
        => BakeItemCore(p.Brush, p.DestinationRect, ProceduralGeometry.CornerRadius.Empty,
            BrushShape.Polygon(p, (float)world.M11), p.Pen, p.IsOutlineAlone, world, opacity, transformSlot, fadeSlot,
            clipSlot, out item);

    // Ellipse variant: an ellipse with a procedural fill batches into the SAME pattern pass (SDF self-AA, no jagged
    // tessellated edges) - the shader branches to the ellipse SDF on the NEGATIVE baked corner radius. Mirrors
    // GradientEllipseCollector.CanBatch/TryAdd but reuses this collector so no separate batch lifecycle is needed.
    /// <summary>THE one statement for the ellipse form - the render unit asks THIS, never its own copy.</summary>
    public static bool WantsBatchEllipse(EllipsePayload p)
    {
        if (!Enabled) return false;
        if (p.Brush is not (PatternBrush or NoiseBrush)) return false;
        if (!RectBatchCollector.CarriesPen(p.Pen, p.IsOutlineAlone)) return false;
        return EllipseBatchCollector.IsCutBatchable(p);
    }

    public bool CanBatchEllipse(EllipsePayload p) => WantsBatchEllipse(p);

    public bool TryAddEllipse(EllipsePayload p, Matrix4x4F world, double opacity, Rectangle<int> scissor, Rect logicalBounds, int transformSlot = 0, int fadeSlot = -1, int clipSlot = -1)
    {
        EnsureCpuCapacity(Count + 1);
        if (Count + 1 > GpuCapacity)
        {
            return false;
        }
        if (!BakeEllipseItem(p, world, opacity, transformSlot, fadeSlot, clipSlot, out var item))
        {
            return false;
        }
        _kind = (int)item.Params.Y;   // the pass this segment draws with; the caller has already flushed on a change
        Items[Count++] = item;
        MarkPending(scissor, logicalBounds);
        return true;
    }

    // Bakes a PatternBrush/NoiseBrush fill for the rect and ellipse collectors; false on a rotated or sheared world.
    private static bool BakeItemCore(Brush brush, Rect destinationRect, ProceduralGeometry.CornerRadius corners,
        BrushShape shape, Pen pen, bool isOutlineAlone, Matrix4x4F world, double opacity, int transformSlot, int fadeSlot,
        int clipSlot, out PatternRectItem item)
    {
        item = default;
        const float eps = 1e-4f;
        if (Math.Abs(world.M12) > eps || Math.Abs(world.M21) > eps)
        {
            return false;   // rotation/shear -> per-unit
        }

        if (!PatternBrushRecord.TryDescribe(brush, out var brushRecord))
        {
            return false;
        }

        var type = brushRecord.Type;
        var color1 = brushRecord.Color1;
        var color2 = brushRecord.Color2;
        var midColor = brushRecord.MidColor;
        var cell = brushRecord.Cell;
        var brushOpacity = brushRecord.Opacity;
        var noise = brushRecord.Noise;

        var sx = world.M11; var sy = world.M22; var tx = world.M41; var ty = world.M42;
        var alpha = (float)(opacity * brushOpacity);

        var c1 = color1.ToVector4();
        c1.W *= alpha;
        var c2 = color2.ToVector4();
        c2.W *= alpha;
        var c3 = midColor.ToVector4();
        c3.W *= alpha;

        RectBatchCollector.BakeStroke(pen, opacity, (float)sx, out var strokeColor, out var stroke0, out var stroke1,
            out var dash, shape.ContourLength(destinationRect, corners));

        var r = destinationRect;
        var rectRadii = RectBatchCollector.BakeRadii(corners, r, sx);
        var radii = shape.RadiiFor(rectRadii);
        item = new PatternRectItem
        {
            Bounds = new Vector4F((float)(r.X * sx + tx), (float)(r.Y * sy + ty), (float)(r.Width * sx), (float)(r.Height * sy)),
            Params = new Vector4F(shape.RadiusFlag(rectRadii), type, (float)(cell * sx), transformSlot),
            Radii = radii,
            Color1 = c1,
            Color2 = c2,
            StrokeColor = new Color(strokeColor),
            Stroke0 = stroke0,
            Stroke1 = stroke1,
            Dash = dash,
            Noise = noise,
            Color3 = c3,
            // .z = the opacity slot - stamped, but NO pass reads it: this carrier folds the whole chain into c1/c2
            // above instead (see `alpha`), so the number sits here for whoever wires the slot up.
            // .w = the ROUNDED CLIP's slot, -1 for none, and this one IS read - in the vertex stage, by both pattern
            // carriers. Anim's spare components rather than fields of their own: the record has no room for either.
            Anim = new Vector4F((float)brushRecord.PhaseOffset, (float)brushRecord.FrozenPhase, fadeSlot, clipSlot),
            Floor = new Vector4F(RectBatchCollector.FloorOf(pen), isOutlineAlone ? 1 : 0, 0, 0)
        };
        return true;
    }
}
