using System;
using System.Collections.Generic;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.FX;
using Adamantium.UI.Rendering.Payloads;

namespace Adamantium.UI.Rendering;

// Fractal batch: draws MANY figures (rounded rects, ellipses, regular polygons) filled or outlined in an escape-time
// fractal (Julia/Mandelbrot) in ONE instanced draw (each = one FractalRectItem; the pixel shader reconstructs the figure
// from an SDF AND iterates the fractal per fragment). A sibling of the pattern/gradient SDF collectors.
// Segment/buffer/overlap/retain machinery comes from SdfBatchCollector; this adds the fractal bake + the Fractal pass.
internal sealed class FractalRectCollector : BrushSdfCollector<FractalRectItem>
{
    /// <summary>What the cache's instance's flow clocks read for the frame being drawn.</summary>
    internal FlowTimes Times { get; init; }

    public static bool Enabled = true;

    // Only zoom past this uses the perturbation deep path; below it the proven float shader path is unchanged (and a
    // reference orbit isn't even computed). The float wall is ~1e5, so switching over well before keeps a smooth handover.
    private const double DeepZoomThreshold = 100.0;

    // Shared reference-orbit buffer: every deep-zoom Quadratic fractal's Z_n orbit, concatenated (each item's Ref.x/.y is
    // its start index + length). One step is a HI/LO pair - xy the float that holds most of Z_n, zw the residue it could
    // not - so a step is a float4. Rebuilt by the walk (orbits are small - <=401 steps each) and uploaded whole.
    private Vector4F[] _orbitCpu = new Vector4F[4096];
    private int _orbitCount;
    private bool _orbitUploaded;

    // A RING, for the same reason the item buffer has one: a walk rewrites the orbit while earlier frames are still
    // reading it, and overwriting one buffer in place hands a frame in flight a half-written orbit. Zoom is where it
    // shows - every crossing of a reference cell forces a walk, so the rewrites come thick and fast.
    private const int OrbitRingDepth = 3;
    private readonly Buffer<Vector4F>[] _orbitRing = new Buffer<Vector4F>[OrbitRingDepth];
    private int _orbitRingIndex;
    private int _orbitGpuCapacity;

    // What each deep slot's orbit was computed FROM, and where it landed. The buffer outlives the frame that built it -
    // BeginFrame runs only on a walk, and replay/patch frames return before it - so a patch may reuse a slice as long as
    // every input the orbit depends on still matches. That is the whole point of quantizing the reference to a grid:
    // panning inside one cell leaves the orbit alone and moves only the offset in Ref.zw.
    private readonly Dictionary<int, OrbitSlice> _orbitSlices = new();

    private readonly record struct OrbitSlice(int Start, int Length, double RefX, double RefY, double Cx, double Cy, int MaxN);


    // Deep zoom is a KIND of its own, not a flag inside one: it is the only path that reads the reference orbit, and
    // the pass that has it must not carry the plain loop as well.
    private const int DeepKind = 6;

    /// <summary>Ceiling on iterations, mirrored by the same bound in the shader's loops. It is what a DEEP zoom spends
    /// its detail on: past ~1e10 a point needs thousands of iterations before it escapes, and a lower cap paints the
    /// whole neighborhood as interior - a flat blob, which reads as "the shader stopped resolving the fractal".</summary>
    public const int MaxIterations = 2000;

    // ONE KIND PER SEGMENT, exactly as the pattern batch does it - each formula is its own pass now, so a segment has to
    // be uniform in kind and the caller flushes on a change. The whole point is that no pass carries the other five
    // formulas plus the perturbation block; putting the selector back into the record would undo it.
    private int _kind;
    private readonly List<int> _segKinds = new();

    public FractalRectCollector() : base(256) { }

    protected override EffectParameter GetInstances(BrushEffect effect) => effect.FractalRects;

    protected override IEffectPass DrawPass => _kind switch
    {
        1 => Effect.FractalBurningShipSdfPass,
        2 => Effect.FractalTricornSdfPass,
        3 => Effect.FractalCelticSdfPass,
        4 => Effect.FractalMultibrotSdfPass,
        5 => Effect.FractalNewtonSdfPass,
        DeepKind => Effect.FractalDeepSdfPass,
        _ => Effect.FractalQuadraticSdfPass
    };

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

    /// <summary>Still the pending segment's kind? A change flushes the batch - the caller asks this before adding,
    /// mirroring PatternRectCollector.SameKind.</summary>
    public bool SameKind(int kind) => !Active || _kind == kind;

    /// <summary>The kind this brush bakes as, for the caller's SameKind check. -1 = not a fractal brush at all.</summary>
    public static int KindOf(Brush brush)
    {
        if (brush is not FractalBrush f) return -1;
        int formula = (int)f.Formula;
        return formula == 0 && f.Zoom > DeepZoomThreshold ? DeepKind : formula;
    }

    protected override void OnBeginFrame(IGraphicsDevice device)
    {
        base.OnBeginFrame(device);
        _segKinds.Clear();
        _orbitCount = 0;
        _orbitSlices.Clear();
        _orbitUploaded = false;
    }

    protected override bool Moves(int first, int count)
    {
        foreach (ref readonly var item in Items.AsSpan(first, count))
        {
            if (item.Julia.Z > 0.5f) return true;
        }

        return false;
    }

    // Feed the shared morph clock to the shader before drawing (only the fractal pass reads Time): a static fractal ignores
    // it; an Animate one drifts C by it. FractalClock advances only while an animating fractal is live, so this is 0 otherwise.
    protected override void DrawSegment(IGraphicsDevice device, Buffer<FractalRectItem> buffer, uint count, uint firstInstance, Matrix4x4F projection)
    {
        if (!EnsureEffectForDraw(device)) return;
        Effect.Time.SetValue((float)(Times?.Fractal ?? 0));

        // Publish the reference-orbit buffer (perturbation deep path). Uploaded ONCE per frame on the first segment; the
        // shader only dereferences Orbits when an instance's Ref.z (deep flag) is set, so 0 is safe when none are deep.
        if (_orbitCount > 0)
        {
            if (!_orbitUploaded)
            {
                if (_orbitGpuCapacity < _orbitCount)
                {
                    // Retire the WHOLE ring: a slot too small for this orbit is too small for the next one too. Handed to
                    // the DEFERRED queue, never disposed here - frames in flight are still reading them.
                    for (var i = 0; i < OrbitRingDepth; i++)
                    {
                        if (_orbitRing[i] != null) device.AddToDeferDisposeQueue(_orbitRing[i]);
                        _orbitRing[i] = null;
                    }
                    _orbitGpuCapacity = System.Math.Max(_orbitCount, 4096);
                }

                _orbitRingIndex = (_orbitRingIndex + 1) % OrbitRingDepth;
                _orbitRing[_orbitRingIndex] ??= Adamantium.Graphics.Buffer.New<Vector4F>(device, (uint)_orbitGpuCapacity,
                    BufferUsageFlags.StorageBuffer | BufferUsageFlags.ShaderDeviceAddress,
                    MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.DeviceLocal);
                _orbitRing[_orbitRingIndex].SetData(_orbitCpu.AsSpan(0, _orbitCount), 0);
                _orbitUploaded = true;
            }
            Effect.Orbits.SetValue(_orbitRing[_orbitRingIndex].GetDeviceAddress());
        }
        else
        {
            Effect.Orbits.SetValue(0UL);
        }

        base.DrawSegment(device, buffer, count, firstInstance, projection);
    }

    /// <summary>THE one statement of which rects this batch draws - render units ask THIS, never a copy.</summary>
    public static bool WantsBatch(RectanglePayload p) =>
        Enabled && p.Brush is FractalBrush && RectBatchCollector.CarriesPen(p.Pen, p.IsOutlineAlone);

    /// <inheritdoc cref="WantsBatch"/>
    public static bool WantsBatchEllipse(EllipsePayload p) =>
        Enabled && p.Brush is FractalBrush && RectBatchCollector.CarriesPen(p.Pen, p.IsOutlineAlone)
        && EllipseBatchCollector.IsCutBatchable(p);

    /// <inheritdoc cref="WantsBatch"/>
    public static bool WantsBatchPolygon(RegularPolygonPayload p) =>
        Enabled && p.Brush is FractalBrush && RectBatchCollector.CarriesPen(p.Pen, p.IsOutlineAlone)
        && !RegularPolygonCollector.NeedsArcLength(p.Pen);

    /// <summary>The fractal this batch draws a unit's figure in, or null for a unit it does not draw.</summary>
    public static FractalBrush FractalOf(IRenderUnit unit) => unit switch
    {
        RenderUnits.RectangleRenderUnit rect when WantsBatch(rect.RectPayload) => rect.RectPayload.Brush as FractalBrush,
        RenderUnits.EllipseRenderUnit ellipse when WantsBatchEllipse(ellipse.EllipsePayload) =>
            ellipse.EllipsePayload.Brush as FractalBrush,
        RenderUnits.RegularPolygonRenderUnit polygon when WantsBatchPolygon(polygon.PolygonPayload) =>
            polygon.PolygonPayload.Brush as FractalBrush,
        _ => null
    };

    // Bake one fractal fill. False only if it can't be baked (rotated/sheared world or a GPU-buffer overflow) - the
    // caller draws it per-unit (the demo stays axis-aligned).
    public bool TryAdd(IRenderUnit unit, Matrix4x4F world, Rectangle<int> scissor, Rect logicalBounds,
        int transformSlot = 0, int clipSlot = -1)
    {
        EnsureCpuCapacity(Count + 1);
        if (Count + 1 > GpuCapacity)
        {
            return false;
        }
        if (FractalOf(unit) is not { } fractal || !BakeItem(unit, world, transformSlot, clipSlot, out var item))
        {
            return false;
        }
        AppendOrbit(fractal, ref item);
        _kind = KindOf(fractal);   // the pass this segment draws with; the caller has already flushed on a change
        Items[Count++] = item;
        MarkPending(scissor, logicalBounds);
        return true;
    }

    // The orbit reference (c for Mandelbrot, z0 for Julia), quantized to a power-of-2 grid near the view span so small
    // pans move only the small float offset; false when the deep path does not apply.
    private static bool DeepReference(FractalBrush f, out double refX, out double refY, out double offX, out double offY)
    {
        refX = refY = offX = offY = 0.0;
        if ((int)f.Formula != 0 || f.Zoom <= DeepZoomThreshold) return false;

        double span = 1.5 / System.Math.Max(f.Zoom, 1e-4);
        double gridStep = System.Math.Pow(2.0, System.Math.Floor(System.Math.Log2(span)));
        // The cell comes from the whole center (coarse + fine), since panning lives in the fine part.
        refX = System.Math.Round((f.Center.X + f.CenterFine.X) / gridStep) * gridStep;
        refY = System.Math.Round((f.Center.Y + f.CenterFine.Y) / gridStep) * gridStep;
        // The OFFSET is where the precision has to survive: subtract the coarse part first - two nearby doubles subtract
        // EXACTLY - and only then add the fine part, which keeps every digit it has.
        offX = (f.Center.X - refX) + f.CenterFine.X;   // viewCenter - reference; rides to the shader in Ref.zw
        offY = (f.Center.Y - refY) + f.CenterFine.Y;
        return true;
    }

    // Appends the double-precision reference orbit (Quadratic past DeepZoomThreshold only) as hi/lo float pairs, which
    // carry ~1e-14 where one float stops at ~1e-7; deltas stay single floats.
    private void AppendOrbit(FractalBrush f, ref FractalRectItem item)
    {
        if (!DeepReference(f, out var refX, out var refY, out var offX, out var offY)) return;

        bool mandelbrot = (int)f.Fractal == 1;   // Mandelbrot: z0 = 0, c = center. Julia: z0 = center, c = the constant.

        DoubleDouble cx, cy, zx, zy;
        if (mandelbrot) { cx = refX; cy = refY; zx = default; zy = default; }
        else { cx = f.C.X; cy = f.C.Y; zx = refX; zy = refY; }

        int maxN = System.Math.Min((int)f.Iterations, MaxIterations);
        int start = _orbitCount;
        EnsureOrbitCapacity(start + maxN + 1);
        int len = 0;
        for (int n = 0; n <= maxN; n++)
        {
            var hiX = (float)zx.Hi; var hiY = (float)zy.Hi;
            _orbitCpu[start + n] = new Vector4F(hiX, hiY,
                (float)((zx.Hi - hiX) + zx.Lo), (float)((zy.Hi - hiY) + zy.Lo));
            len++;
            var zx2 = zx * zx;
            var zy2 = zy * zy;
            var xy = zx * zy;
            zx = zx2 - zy2 + cx;
            zy = xy + xy + cy;
            if (zx.Hi * zx.Hi + zy.Hi * zy.Hi > 1e12) break;   // diverged - stop before the squared value overflows float
        }
        _orbitCount = start + len;
        item.Ref = new Vector4F(start, len, (float)offX, (float)offY);   // start, length, (viewCenter - ref) offset. Length > 0 arms deep path.
        _orbitSlices[Count] = new OrbitSlice(start, len, refX, refY, cx.Hi, cy.Hi, maxN);   // Count is the slot this item is about to take
    }

    /// <summary>Stamp a PATCHED record's Ref from the orbit this slot already owns, or false when that orbit no longer
    /// describes it and only a walk can rebuild one. Panning inside a reference cell is the case worth keeping cheap:
    /// the orbit is unchanged and only the offset moves, which is exactly what the grid quantization buys.</summary>
    public bool TryStampOrbit(int slot, FractalBrush f, ref FractalRectItem item)
    {
        if (!DeepReference(f, out var refX, out var refY, out var offX, out var offY)) return true;   // shallow: no orbit to stamp
        if (!_orbitSlices.TryGetValue(slot, out var slice)) return false;

        bool mandelbrot = (int)f.Fractal == 1;
        double cx = mandelbrot ? refX : f.C.X;
        double cy = mandelbrot ? refY : f.C.Y;
        if (refX != slice.RefX || refY != slice.RefY || cx != slice.Cx || cy != slice.Cy) return false;
        if (System.Math.Min((int)f.Iterations, MaxIterations) != slice.MaxN) return false;

        item.Ref = new Vector4F(slice.Start, slice.Length, (float)offX, (float)offY);
        return true;
    }

    private void EnsureOrbitCapacity(int n)
    {
        if (_orbitCpu.Length >= n) return;
        int cap = _orbitCpu.Length;
        while (cap < n) cap *= 2;
        System.Array.Resize(ref _orbitCpu, cap);
    }

    /// <summary>Bake a unit's figure into an instance record without appending it, for the walk and the patch.</summary>
    public static bool BakeItem(IRenderUnit unit, Matrix4x4F world, int transformSlot, int clipSlot,
        out FractalRectItem item)
    {
        var opacity = unit.RenderData?.Opacity ?? 1.0;
        var scale = (float)world.M11;
        switch (unit)
        {
            case RenderUnits.RectangleRenderUnit { RectPayload: var p }:
                if (!BakeFigure(p.Brush, p.DestinationRect, p.CornerRadius, BrushShape.Rect, p.Pen, p.IsOutlineAlone,
                        world, opacity, transformSlot, clipSlot, unit.FadeSlot, out item))
                {
                    return false;
                }

                var stroke = item.StrokeColor.ToVector4();
                item.Inset = RectBatchCollector.BakeBorder(p, opacity, world.M11, world.M22, ref stroke);
                item.StrokeColor = new Color(stroke);
                return true;

            case RenderUnits.EllipseRenderUnit { EllipsePayload: var p }:
                return BakeFigure(p.Brush, p.DestinationRect, ProceduralGeometry.CornerRadius.Empty,
                    BrushShape.Ellipse(p, scale), p.Pen, p.IsOutlineAlone, world, opacity, transformSlot, clipSlot,
                    unit.FadeSlot, out item);

            case RenderUnits.RegularPolygonRenderUnit { PolygonPayload: var p }:
                return BakeFigure(p.Brush, p.DestinationRect, ProceduralGeometry.CornerRadius.Empty,
                    BrushShape.Polygon(p, scale), p.Pen, p.IsOutlineAlone, world, opacity, transformSlot, clipSlot,
                    unit.FadeSlot, out item);

            default:
                item = default;
                return false;
        }
    }

    private static bool BakeFigure(Brush brush, Rect r, ProceduralGeometry.CornerRadius corners, BrushShape shape,
        Pen pen, bool isOutlineAlone, Matrix4x4F world, double opacity, int transformSlot, int clipSlot, int fadeSlot,
        out FractalRectItem item)
    {
        // Position -> world; the fractal maps the fragment to the complex plane (center/zoom are complex-plane values,
        // NOT scaled by the device scale - only the corner radius + stroke are px).
        item = default;
        const float eps = 1e-4f;
        if (Math.Abs(world.M12) > eps || Math.Abs(world.M21) > eps)
        {
            return false;   // rotation/shear -> per-unit
        }
        if (brush is not FractalBrush f)
        {
            return false;
        }

        var sx = world.M11; var sy = world.M22; var tx = world.M41; var ty = world.M42;
        var alpha = (float)(opacity * f.Opacity);

        var c1 = RectBatchCollector.WithOpacity(f.Color1, alpha);
        var c2 = RectBatchCollector.WithOpacity(f.Color2, alpha);

        RectBatchCollector.BakeStroke(pen, opacity, (float)sx, out var strokeColor, out var stroke0, out var stroke1,
            out var dash, shape.ContourLength(r, corners));

        var rectRadii = RectBatchCollector.BakeRadii(corners, r, sx);
        item = new FractalRectItem
        {
            Bounds = new Vector4F((float)(r.X * sx + tx), (float)(r.Y * sy + ty), (float)(r.Width * sx), (float)(r.Height * sy)),
            Params = new Vector4F(shape.RadiusFlag(rectRadii), (int)f.Fractal, transformSlot, f.Iterations),
            Radii = shape.RadiiFor(rectRadii),
            // The center the FLOAT path maps fragments through is the WHOLE center - coarse plus fine. It is the only
            // reader that wants them added: this path lives at shallow zoom, where the sum loses nothing, while the deep
            // path deliberately keeps them apart and sends the small one on its own in Ref.zw.
            Geom = new Vector4F((float)(f.Center.X + f.CenterFine.X), (float)(f.Center.Y + f.CenterFine.Y),
                                (float)f.Zoom, (float)f.Power),   // .w = Multibrot exponent (MorphSpeed lives on FractalClock now)
            Julia = new Vector4F((float)f.C.X, (float)f.C.Y, f.Animate ? 1f : 0f, (int)f.Formula),
            Color1 = c1,
            Color2 = c2,
            StrokeColor = new Color(strokeColor),
            Stroke0 = stroke0,
            Stroke1 = stroke1,
            Dash = dash,
            // .x the rounded ancestor clip, .y the opacity slot its alpha comes from (-1 = none for either). Until the
            // slot was read here a faded ancestor reached a fractal only through a full re-bake, so it lagged behind
            // every neighbor on the Opacity stand until something forced a walk. .z the pen's floor, in device pixels.
            Clip = new Vector4F(clipSlot, fadeSlot, RectBatchCollector.FloorOf(pen), isOutlineAlone ? 1 : 0)
        };
        return true;
    }
}
