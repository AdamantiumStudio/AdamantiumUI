using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Extensions;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Mathematics.Triangulation;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Fill;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.FX;
using Adamantium.UI.Rendering.Payloads;
using Adamantium.UI.Rendering.Retained;

namespace Adamantium.UI.Rendering.RenderUnits;

/// <summary>Counts units gaining or losing out-of-pass machinery, so caches rebuild their pre-render lists only then.
/// Non-generic so there is one counter, not one per payload type.</summary>
public static class RenderUnitMachinery
{
    private static long _version;

    public static long Version => System.Threading.Interlocked.Read(ref _version);

    internal static void Bump() => System.Threading.Interlocked.Increment(ref _version);
}

public abstract class RenderUnit<TPayload> : DeferredDisposableObject, IRenderUnit, IInstanceableFill, IPlacedRenderUnit
    where TPayload : class
{
    protected RenderUnit(IDrawCommand command, RenderUnitContext context) : base(context.GraphicsDevice)
    {
        Context = context;
        DrawCommand = command;
        Payload = DrawCommand.Payload as TPayload;
    }

    // All the shared services (device, effects, resource factory, buffer manager) live here, so adding a new one is a
    // one-line change to RenderUnitContext instead of a new parameter on every unit constructor and the factory.
    protected RenderUnitContext Context { get; }

    public TPayload Payload { get; protected set; }

    public UIBasicEffect UIBasicEffect => Context.UIBasicEffect;

    protected StrokeEffect StrokeEffect => Context.StrokeEffect;

    // Analytic-AA fill fringe (GPU coverage edge). On by default; toggle off to A/B against MSAA.
    public static bool UseGpuFill { get; set; } = true;

    protected FillFringeEffect FillFringeEffect => Context.FillFringeEffect;

    protected GpuBufferManager BufferManager => Context.BufferManager;

    // Backing fields so each real change bumps RenderUnitMachinery for the pre-render list.
    private UIRenderComponent _strokeRenderer, _fillFringeRenderer, _geometryRenderer;

    public UIRenderComponent StrokeRenderer
    {
        get => _strokeRenderer;
        set => Set(ref _strokeRenderer, value);
    }

    // The analytic-AA coverage fringe around a solid fill's contour (drawn on top of the body). Null = no fill AA.
    public UIRenderComponent FillFringeRenderer
    {
        get => _fillFringeRenderer;
        set => Set(ref _fillFringeRenderer, value);
    }

    public UIRenderComponent GeometryRenderer
    {
        get => _geometryRenderer;
        set => Set(ref _geometryRenderer, value);
    }

    // Only a change from "has one" to "has none" or back moves the version: swapping one renderer for another leaves
    // the unit in the list it was already in. Each renderer tests depth as the context says.
    private void Set(ref UIRenderComponent field, UIRenderComponent value)
    {
        var had = field != null;
        field = value;
        if (value != null) value.DepthTest = Context.DepthTest;
        if (had != (value != null)) RenderUnitMachinery.Bump();
    }

    /// <summary>This unit still draws something PER-UNIT once its fill has been batched - a fringe the instanced path
    /// doesn't cover, or a stroke. Those bake their transform from <c>RenderData</c> at record time, so a motion node
    /// carrying such a unit can't move by writing its slot alone (see MarkNodeNotAware).</summary>
    public bool HasPerUnitOverlay => FillFringeRenderer != null || StrokeRenderer != null;

    // --- retained geometry-instancing (IInstanceableFill) -------------------------------------------------------------
    public bool FillInstanced { get; set; }

    // Not instanceable by default (a unit draws its fill body per-unit). GeometryRenderUnit overrides this for solid
    // arbitrary geometry so N identical shapes collapse to one instanced draw.
    public virtual bool TryGetInstancedFill(out GeometryKey key, out object mesh, out Vector4F color)
    {
        key = default;
        mesh = null;
        color = default;
        return false;
    }

    protected void ProcessStrokeData(Pen pen, Geometry geometry)
    {
        // No pen (thickness -> 0, or no/transparent stroke brush): DROP any existing stroke so it vanishes, rather than
        // leaving the last-built stroke on screen (or - the bug - letting TryRepoint deref a null pen and NRE the frame).
        if (pen == null)
        {
            StrokeRenderer?.DeferDispose();
            StrokeRenderer = null;
            return;
        }

        StrokeRenderer?.DeferDispose();
        StrokeRenderer = null;

        // Every stroke is drawn on the GPU from its contours: one OR many (combined/group geometry, shapes with holes),
        // open or closed, with dashes, trim, every cap and join and any brush. A geometry with no contour has no stroke.
        if (StrokeEffect == null || !TryGetStrokeContours(pen, geometry, out var prepared)) return;

        StrokeRenderer = new GpuStrokeRenderComponent(GraphicsDevice, UIBasicEffect, StrokeEffect, prepared.Contours,
            prepared.Batches, pen, BufferManager)
        {
            ResourceFactory = ResourceFactory,
            Owner = DrawCommand.Component,
            RenderData = DrawCommand.RenderData,
        };
    }

    // Every outline contour of a stroke (combined/group geometry yields several), each as its raw points plus whether it
    // is a closed loop. False for a brush that paints nothing here or a geometry with no contour.
    private static bool TryGetStrokeContours(Pen pen, Geometry geometry, out PreparedStroke contours)
    {
        contours = null;
        if (!GpuStrokeRenderComponent.Paints(pen)) return false;

        var mesh = geometry?.Mesh;
        if (mesh == null || mesh.Contours.Count == 0) return false;

        // Made where the geometry was processed - a map tile's lines on a worker - or here, for one that was not.
        var prepared = geometry.StrokeForDrawing;
        if (prepared.Contours.Count == 0) return false;
        contours = prepared;
        return true;
    }

    // On a geometry change, try to rewrite the existing GPU stroke's points in place (same topology + size-compatible
    // pen) instead of rebuilding it - the resize fast path. False (caller rebuilds via ProcessStrokeData) on a
    // topology/pen-size change.
    protected bool TryUpdateStroke(Pen pen, Geometry geometry)
    {
        if (pen == null || StrokeRenderer is not GpuStrokeRenderComponent gpuStroke) return false;
        if (!TryGetStrokeContours(pen, geometry, out var contours)) return false;
        if (!gpuStroke.TryUpdateGeometry(contours.Contours, pen)) return false;

        gpuStroke.RenderData = DrawCommand.RenderData;
        return true;
    }

    // Analytic AA: build a GPU coverage fringe around a SOLID fill's CLOSED contours, drawn over the body for a soft
    // ~1px edge. Only a solid-color fill with a real closed contour gets it; otherwise no fringe (no fill AA).
    /// <summary>True when this unit's fringe is drawn by the INSTANCED path (one shared ring per mesh, drawn with the
    /// body's instance buffer), so building a per-unit one would draw it twice. See InstancedFillCollector.</summary>
    protected virtual bool FringeInstanced => false;

    protected void ProcessFillFringe(Geometry geometry, Brush brush)
    {
        FillFringeRenderer?.DeferDispose();
        FillFringeRenderer = null;
        if (FringeInstanced) return;
        // A solid/gradient/pattern/noise fill gets an analytic-AA fringe (the ring is colored by the gradient, or a flat
        // representative color for a procedural pattern/noise - so a tessellated procedural shape no longer has aliased
        // edges). Image/null fills still don't.
        if (!UseGpuFill || FillFringeEffect == null || brush is not (SolidColorBrush or GradientBrush or PatternBrush or NoiseBrush)) return;

        // Feather the RESOLVED fill boundary (outer outline + holes, extracted from the fill mesh) so self-intersecting /
        // holed shapes get their inner edges AA'd too; fall back to the raw path contours if extraction finds nothing.
        var contours = FillBoundary.LoopsOf(geometry) ?? BuildFillContours(geometry);
        if (contours == null) return;

        // The edge spans its gradient over the body's box, so a sector or a framed rect gets the body's colors.
        FillFringeRenderer = new GpuFillRenderComponent(GraphicsDevice, UIBasicEffect, FillFringeEffect, contours, brush,
            BufferManager, PreparedFill.CutBoxOf(geometry))
        {
            GradientBox = (GeometryRenderer as GeometryRenderComponent)?.GradientBox
        };
        FillFringeRenderer.RenderData = DrawCommand.RenderData;
    }

    // The closed contours (>= 3 points) of a solid fill that get an analytic-AA fringe. Null when there are none, or when
    // there is no body for them to edge (a geometry of lines only).
    private static List<(Adamantium.Mathematics.Vector2<double>[] Points, bool IsClosed)> BuildFillContours(Geometry geometry)
    {
        var mesh = geometry?.Mesh;
        if (mesh is not { HasPoints: true } || mesh.Contours.Count == 0) return null;

        List<(Adamantium.Mathematics.Vector2<double>[] Points, bool IsClosed)> contours = [];
        foreach (var contour in mesh.Contours)
            if (contour.IsGeometryClosed && contour.Points is { Length: >= 3 })
                contours.Add((contour.Points, true));
        return contours.Count == 0 ? null : contours;
    }

    // Syncs the fringe on update: rebuilt on geometry changes; a brush change only repoints it, unless a fill with no
    // fringe became solid.
    protected void UpdateFillFringe(Geometry geometry, Brush brush, bool rebuild, bool brushChanged)
    {
        if (FringeInstanced)
        {
            // The fill just became instance-drawn (e.g. a gradient turned solid): drop the per-unit fringe so the shared
            // ring isn't doubled by it.
            FillFringeRenderer?.DeferDispose();
            FillFringeRenderer = null;
            return;
        }
        if (rebuild)
        {
            // Same-topology resize -> rewrite the fringe contours in place (no new component / allocation); otherwise
            // (contour count or a contour's point count changed) rebuild it.
            if (brush is SolidColorBrush solid && FillFringeRenderer is GpuFillRenderComponent existingFringe)
            {
                var contours = FillBoundary.LoopsOf(geometry) ?? BuildFillContours(geometry);
                if (contours != null && existingFringe.TryUpdateContours(contours, solid, PreparedFill.CutBoxOf(geometry)))
                {
                    FillFringeRenderer.RenderData = DrawCommand.RenderData;
                    return;
                }
            }
            ProcessFillFringe(geometry, brush);
            return;
        }
        if (!brushChanged) return;
        if (FillFringeRenderer is GpuFillRenderComponent fringe)
        {
            fringe.Brush = brush;
        }
        else if (UseGpuFill && FillFringeEffect != null && brush is (SolidColorBrush or GradientBrush or PatternBrush or NoiseBrush))
        {
            // A brush swap does not change the geometry, and re-tessellating here would put that write back on the
            // render thread - the payload already tessellated on the record thread.
            ProcessFillFringe(geometry, brush);
        }
    }

    protected IResourceFactory ResourceFactory => Context.ResourceFactory;
    protected IDrawCommand DrawCommand { get; set; }
    /// <summary>The record-time state of the command this unit draws - see IRenderUnit.RenderData.</summary>
    public RenderData RenderData => DrawCommand?.RenderData;
    protected IGraphicsDevice GraphicsDevice => Context.GraphicsDevice;

    public IUIComponent Component => DrawCommand.Component;

    // Overwrites the record-time opacity with the element's OWN alpha from the frozen snapshot (RenderCache) - every
    // consumer (batch FillOpacity, the per-unit fill/stroke/fringe) reads RenderData.Opacity, so one write covers them
    // all. What an ANCESTOR contributes does not come through here: that is the fade chain, read from the slot table at
    // draw time, so fading a container costs one float instead of a re-bake of its whole subtree.
    // A group's mask is drawn at full strength: the element's opacity and its fades reach the group it lets through, and
    // would reach it twice if the mask carried them too.
    public void SetEffectiveOpacity(float opacity)
    {
        if (DrawCommand?.RenderData is { } rd) rd.Opacity = rd.DrawsMask ? 1f : opacity;
    }

    public int FadeSlot { get; private set; } = -1;

    public void SetFadeSlot(int slot) => FadeSlot = DrawCommand?.RenderData is { DrawsMask: true } ? -1 : slot;

    public virtual void Update(Matrix4x4F transform, Matrix4x4F projection, double renderScale)
    {
        // Share the current RenderData with every renderer each frame, so opacity-only changes reach fringe and stroke.
        var renderData = DrawCommand?.RenderData;
        if (renderData != null)
        {
            renderData.RenderScale = renderScale;
            if (GeometryRenderer != null) GeometryRenderer.RenderData = renderData;
            if (FillFringeRenderer != null) FillFringeRenderer.RenderData = renderData;
            // The edge spans its gradient over the body's box as the body has it now - after a resize too.
            if (FillFringeRenderer is GpuFillRenderComponent fringe)
                fringe.GradientBox = (GeometryRenderer as GeometryRenderComponent)?.GradientBox;
            if (StrokeRenderer != null) StrokeRenderer.RenderData = renderData;
        }
        // Place() FIRST, then hand the result to every renderer: a draw carrying its own placement must move its body,
        // its AA fringe and its stroke together, and this is the only spot all three pass through. RenderData cannot
        // hold the composed matrix instead - Update overwrites TransformMatrix from the visual walk on every draw, so
        // anything folded in at record time is gone by the first frame.
        var placed = Place(transform);
        GeometryRenderer?.Update(placed, projection);
        FillFringeRenderer?.Update(placed, projection);
        StrokeRenderer?.Update(placed, projection);
    }

    /// <summary>Where this unit's draw sits ON TOP of the element's world transform: its payload's
    /// <see cref="IPlacedPayload.LocalTransform"/> - as its placement shows it now, when it has one - identity for a draw
    /// that carries none.</summary>
    public Matrix4x4F Place(Matrix4x4F world) => Payload switch
    {
        IPlacedPayload { Placement: not null } => PlacedMatrix * world,
        IPlacedPayload placed => placed.LocalTransform * world,
        _ => world
    };

    /// <summary>What an instance bakes: <see cref="Place"/>, except that a placement's matrix rides the instance's
    /// transform slot instead.</summary>
    public Matrix4x4F PlaceBaked(Matrix4x4F world) => Payload switch
    {
        IPlacedPayload { Placement: not null } => world,
        IPlacedPayload placed => placed.LocalTransform * world,
        _ => world
    };

    /// <summary>The placement the draw moves with, or null.</summary>
    public Placement Placement => (Payload as IPlacedPayload)?.Placement;

    /// <summary>The <see cref="Placement"/>'s matrix as this unit's renderer shows it now; written by the render cache.</summary>
    internal Matrix4x4F PlacedMatrix = Matrix4x4F.Identity;

    IPlacedPayload IPlacedRenderUnit.Placed => Payload as IPlacedPayload;

    Matrix4x4F IPlacedRenderUnit.PlacedMatrix
    {
        get => PlacedMatrix;
        set => PlacedMatrix = value;
    }

    /// <summary>Has this unit anything to do out of the render pass at all? The sweep below runs on EVERY frame over
    /// every unit of every group, and for a batched rect - which is most of a scene - all three of these are null, so it
    /// was three virtual calls to do nothing. Asked as a field read instead.</summary>
    public bool NeedsPreRender => _geometryRenderer != null || _fillFringeRenderer != null || _strokeRenderer != null;

    public bool AwaitsFrame => _geometryRenderer?.AwaitsFrame == true;

    public bool DrawsMoving => StrokeRenderer is GpuStrokeRenderComponent { DrawsMoving: true };

    public void SetNoisePhase(double phase)
    {
        if (StrokeRenderer is GpuStrokeRenderComponent stroke) stroke.NoisePhase = phase;
    }

    /// <summary>Places what was just built in the walk - after this frame's <see cref="PreRender"/>, inside the pass - and
    /// fills its fringe's and stroke's buffers, which would otherwise be drawn from unwritten memory. Their writes are
    /// the host's, so the pass need not be left for them.</summary>
    protected void PrepareBuiltLate(Matrix4x4F transform, Matrix4x4F projection, double renderScale)
    {
        Update(transform, projection, renderScale);
        FillFringeRenderer?.PreRender();
        StrokeRenderer?.PreRender();
    }

    public virtual void PreRender()
    {
        GeometryRenderer?.PreRender();
        FillFringeRenderer?.PreRender();
        StrokeRenderer?.PreRender();
    }

    public virtual void Render()
    {
        // Body first, then its analytic-AA fringe on top of the edge, then the stroke over the fill. The body is SKIPPED
        // when it went to the retained instanced renderer (FillInstanced) - its fringe/stroke still draw over the instance.
        if (!FillInstanced) GeometryRenderer?.Render();
        FillFringeRenderer?.Render();
        StrokeRenderer?.Render();
    }

    public abstract void UpdateWithDrawCommand(IDrawCommand drawCommand);
    public virtual bool Match(IDrawCommand drawCommand)
    {
        return DrawCommand.Payload.GetType() == drawCommand.Payload.GetType();
    }

    public object Content => (DrawCommand?.Payload as IRenderCachePolicy)?.Content;

    protected override void Dispose(bool disposeManagedResources)
    {
        // The unit owns its renderers (their vertex/index buffers and text render targets), so dispose them too.
        // The unit itself is disposed via the deferred queue (after the frame fence), so disposing them now is safe.
        GeometryRenderer?.Dispose();
        FillFringeRenderer?.Dispose();
        StrokeRenderer?.Dispose();
        base.Dispose(disposeManagedResources);
    }
}

public class GeometryRenderUnit : RenderUnit<GeometryPayload>, IStrokeOnlyUnit
{
    GpuStrokeRenderComponent IStrokeOnlyUnit.Stroke =>
        Payload.Brush == null && FillFringeRenderer == null ? StrokeRenderer as GpuStrokeRenderComponent : null;

    public GeometryRenderUnit(IDrawCommand command, RenderUnitContext context) : base(command, context)
    {
        // No ProcessGeometry here: the payload tessellated on the RECORD thread (see GeometryPayload). The applier only
        // freezes a copy of the result.
        _frozenMesh = FillOf(Payload);
        GeometryRenderer = new GeometryRenderComponent(GraphicsDevice, UIBasicEffect, Payload.Geometry.Mesh, _frozenMesh, Payload.LiveBrush, BufferManager, ResourceFactory);
        GeometryRenderer.RenderData = DrawCommand.RenderData;
        GeometryRenderer.Owner = DrawCommand.Component;
        ProcessFillFringe(Payload.Geometry, Payload.Brush);
        ProcessStrokeData(Payload.Pen, Payload.Geometry);
    }

    // Solid arbitrary geometry is instanceable: N identical Paths share one mesh + one instanced draw. A gradient/image
    // fill (or a mesh with no vertices) falls back to the per-unit body. The instanced applier reads the FROZEN mesh
    // snapshot (captured at record after ProcessGeometry), never the live Geometry.Mesh - so it is render-thread safe.
    private FrozenMesh _frozenMesh;

    // A fill the instanced path draws BODY AND EDGE for builds no per-unit fringe at all: one drawn from its curves, or
    // a brush that has an instanced fringe pass on a mesh that has a ring. What is left per-unit is a mesh with no closed
    // boundary, or a fill kind with no instanced pass at all.
    protected override bool FringeInstanced => DrawsCurves || HasInstancedFringe;

    // A fringe of its own built for a brush the instanced path did not take is not drawn while that path draws the edge
    // again: both would darken it.
    public override void Render()
    {
        if (!FillInstanced)
        {
            EnsureBody();
            GeometryRenderer?.Render();
        }

        if (!(FillInstanced && FringeInstanced)) FillFringeRenderer?.Render();
        StrokeRenderer?.Render();
    }

    private FrozenMesh _bodyCutFor;

    private static FrozenMesh FillOf(GeometryPayload payload) =>
        payload.Brush != null ? FrozenMesh.From(payload.Geometry, payload.Outline, payload.FillsFromTriangles) : null;

    private void EnsureBody()
    {
        if (_frozenMesh is not { Vertices.Length: 0 } frozen || ReferenceEquals(_bodyCutFor, frozen) ||
            GeometryRenderer is not GeometryRenderComponent body)
        {
            return;
        }

        _bodyCutFor = frozen;
        if (frozen.Loops is not { Count: > 0 } loops)
        {
            return;
        }

        var rings = new List<Vector2<double>[]>(loops.Count);
        foreach (var (points, _) in loops)
        {
            rings.Add(points);
        }

        var mesh = new Mesh();
        mesh.SetPoints(RingFill.Fill(rings, frozen.FillRule).ToArray());
        body.UpdateGeometry(mesh);
    }

    /// <summary>The shared shape its instanced fill is drawn from, whatever brush fills it.</summary>
    internal bool TryGetBatchedKey(out GeometryKey key) => TryBatchedShape(out _, out key);

    private bool TryBatchedShape(out FrozenMesh shape, out GeometryKey key)
    {
        shape = _frozenMesh;
        key = default;
        if (shape == null) return false;
        if (DrawsCurves)
        {
            key = shape.CurveKey;
            return true;
        }

        if (shape.Vertices.Length == 0) return false;
        key = shape.Key;
        return true;
    }

    /// <summary>This unit's AA edge rides the instanced flush, where it is drawn AFTER every pending fill - so it is the
    /// one that can land on a later shape's fill (see the overlap flush in the draw loop).</summary>
    public bool HasInstancedFringe =>
        InstancedFillCollector.Enabled && !DrawsCurves && _frozenMesh is { Ring.Length: > 0 } &&
        Payload.Brush is SolidColorBrush or GradientBrush or PatternBrush or NoiseBrush;

    /// <summary>Whether its instanced fill is drawn from its curves, its edge exact with it: no fringe at all.</summary>
    public bool DrawsCurves =>
        InstancedFillCollector.Enabled && InstancedFillCollector.CurvesEnabled && _frozenMesh?.Curves != null &&
        Payload.Brush is SolidColorBrush or GradientBrush or PatternBrush or NoiseBrush or TileBrush or MaterialBrush;

    public override bool TryGetInstancedFill(out GeometryKey key, out object mesh, out Vector4F color)
    {
        key = default; mesh = null; color = default;
        if (Payload.Brush is not SolidColorBrush solid) return false;
        // Instanceable if the frozen mesh has drawable vertices - an indexed OR a non-indexed triangle list. UI shape
        // fills tessellate to a NON-indexed list; the retained renderer picks DrawIndexed vs Draw off the topology.
        if (!TryBatchedShape(out var fm, out var shapeKey)) return false;

        key = shapeKey;
        mesh = fm;
        var c = solid.Color.ToVector4();
        // same bake as the per-unit fill: color x brush opacity x element opacity
        c.W *= (float)(solid.Opacity * (DrawCommand?.RenderData?.Opacity ?? 1.0f));
        color = c;
        return true;
    }

    // Gradient sibling of TryGetInstancedFill: a GRADIENT fill on arbitrary geometry batches through the gradient
    // instanced-fill path. Returns the shared-mesh key (same fingerprint, so identical shapes still merge), the frozen
    // mesh, the (frozen) gradient brush, and the shape's LOCAL bounds (the shader maps a fragment's local pos to a uv).
    public bool TryGetInstancedGradientFill(out GeometryKey key, out object mesh, out GradientBrush brush,
        out Rect localBounds, out double opacity)
    {
        key = default; mesh = null; brush = null; localBounds = default; opacity = 1.0;
        if (Payload.Brush is not GradientBrush g) return false;
        if (!TryBatchedShape(out var fm, out var shapeKey)) return false;

        key = shapeKey;
        mesh = fm;
        brush = g;
        localBounds = fm.Bounds;
        opacity = DrawCommand?.RenderData?.Opacity ?? 1.0;
        return true;
    }

    // Pattern/noise sibling of TryGetInstancedGradientFill: a PatternBrush/NoiseBrush fill on arbitrary geometry batches
    // through the pattern instanced-fill path - the SAME procedural brushes the SDF rect batch handles, now on any shape.
    // Returns the shared-mesh key, the frozen mesh, the brush, and the shape's LOCAL bounds (the shader maps a fragment's
    // local pos to the pattern origin).
    /// <summary>The distance field a halo on this geometry reads, baked once per SHAPE and shared by every element that
    /// wears it. Null when the mesh has no boundary to measure from - then the element simply wears no band.</summary>
    internal ITexture HaloField(out Rect localBounds, out double range)
    {
        localBounds = default;
        range = 0;
        // Text wears no band, in a color or in a brush: its shadow is its glyphs'.
        if (_frozenMesh is not { HasPoints: true } fm || Payload.Outline is { LetterSize: > 0 }) return null;

        localBounds = fm.Bounds;
        return Context.HaloFields.GetOrCreate(fm, ResourceFactory, out range);
    }

    /// <summary>This geometry's fill as one TEXTURED instance: the shared mesh, its local box, and the texture to bind.
    /// False for anything but an ImageBrush, or while its source is still decoding (the next re-render picks it up).</summary>
    public bool TryGetInstancedTexturedFill(out GeometryKey key, out object mesh, out TileBrush brush,
        out Rect localBounds, out double opacity, out ITexture texture)
    {
        key = default; mesh = null; brush = null; localBounds = default; opacity = 1.0; texture = null;
        if (Payload.Brush is not TileBrush image) return false;
        if (!TryBatchedShape(out var fm, out var shapeKey)) return false;
        // Baked at the SAME box the shader maps its UVs from (localBounds below) - the geometry's own bounds are a
        // different box, and the picture then sampled at a shifted scale and spilled past the shape.
        texture = TextureBatchCollector.BrushTexture(image, ResourceFactory, fm.Bounds.Size, DrawCommand.Component);
        if (texture == null) return false;

        key = shapeKey;
        mesh = fm;
        brush = image;
        localBounds = fm.Bounds;
        opacity = DrawCommand?.RenderData?.Opacity ?? 1.0;
        return true;
    }

    /// <summary>The picture this geometry's brush names, if it names one. Baked at the MESH's box rather than at a
    /// destination rect: a tessellated shape has no rectangle of its own.</summary>
    internal ITexture BrushTexture() => TextureBatchCollector.BrushTexture(Payload.Brush, ResourceFactory,
        _frozenMesh?.Bounds.Size ?? default, DrawCommand?.Component);

    /// <summary>This geometry's fill as one BACKDROP MATERIAL instance. The material carries no picture of its own - it
    /// is bound at draw time - so only the shared mesh and the brush are reported here.</summary>
    public bool TryGetInstancedMaterialFill(out GeometryKey key, out object mesh, out MaterialBrush brush,
        out Rect localBounds, out double opacity)
    {
        key = default; mesh = null; brush = null; localBounds = default; opacity = 1.0;
        if (Payload.Brush is not MaterialBrush material) return false;
        if (!TryBatchedShape(out var fm, out var shapeKey)) return false;

        key = shapeKey;
        mesh = fm;
        brush = material;
        localBounds = fm.Bounds;
        opacity = DrawCommand?.RenderData?.Opacity ?? 1.0;
        return true;
    }

    public bool TryGetInstancedPatternFill(out GeometryKey key, out object mesh, out Brush brush,
        out Rect localBounds, out double opacity)
    {
        key = default; mesh = null; brush = null; localBounds = default; opacity = 1.0;
        if (Payload.Brush is not (PatternBrush or NoiseBrush)) return false;
        if (!TryBatchedShape(out var fm, out var shapeKey)) return false;

        key = shapeKey;
        mesh = fm;
        brush = Payload.Brush;
        localBounds = fm.Bounds;
        opacity = DrawCommand?.RenderData?.Opacity ?? 1.0;
        return true;
    }

    public override void UpdateWithDrawCommand(IDrawCommand drawCommand)
    {
        if (drawCommand.Payload is not GeometryPayload inputPayload) return;

        // Capture the old pen/brush BEFORE reassigning Payload, otherwise the comparisons below are always equal.
        var oldPen = Payload.Pen;
        var oldBrush = Payload.Brush;
        var rebuild = Payload.RequiresBufferRebuild(inputPayload);

        // Geometry change: rewrite the body's buffers in place (no new component / no Vulkan allocation - the resize/
        // animation fast path). The brush is a cheap repoint, applied either way.
        // A fill drawn from triangles for one color and from curves for another is made again when the brush turns.
        if (rebuild || _frozenMesh == null && inputPayload.Brush != null ||
            inputPayload.FillsFromTriangles != Payload.FillsFromTriangles)
        {
            // Tessellated already, on the record thread that built inputPayload - the applier must not rebuild it here.
            _frozenMesh = FillOf(inputPayload);
            ((GeometryRenderComponent)GeometryRenderer).UpdateGeometry(inputPayload.Geometry.Mesh, _frozenMesh);
        }
        ((GeometryRenderComponent)GeometryRenderer).Background = inputPayload.LiveBrush;

        DrawCommand = drawCommand;
        Payload = inputPayload;
        if (GeometryRenderer != null)
        {
            GeometryRenderer.RenderData = DrawCommand.RenderData;
            GeometryRenderer.Owner = DrawCommand.Component;
        }

        // Analytic-AA fringe follows the fill: cheap brush/color change repoints it, a geometry change rebuilds it.
        UpdateFillFringe(inputPayload.Geometry, inputPayload.Brush, rebuild, !Equals(oldBrush, inputPayload.Brush));

        // Stroke: geometry change -> full rebuild; pen-only change -> try a cheap uniform repoint (dash offset /
        // thickness / color / trim animation) on the existing GPU stroke, rebuilding only if the buffer sizes change.
        if (rebuild)
        {
            if (!TryUpdateStroke(inputPayload.Pen, inputPayload.Geometry)) ProcessStrokeData(inputPayload.Pen, inputPayload.Geometry);
        }
        else if (!Equals(oldPen, inputPayload.Pen))
        {
            if (StrokeRenderer is not GpuStrokeRenderComponent gs || !gs.TryRepoint(inputPayload.Pen)) ProcessStrokeData(inputPayload.Pen, inputPayload.Geometry);
        }
    }
}

public class LineRenderUnit : RenderUnit<LinePayload>, IStrokeOnlyUnit
{
    GpuStrokeRenderComponent IStrokeOnlyUnit.Stroke => StrokeRenderer as GpuStrokeRenderComponent;

    public LineRenderUnit(IDrawCommand command, RenderUnitContext context) : base(command, context)
    {
        var geometry = new LineGeometry(Payload.LineStart, Payload.LineEnd);
        geometry.ProcessGeometry(GeometryType.Both);
        ProcessStrokeData(Payload.Pen, geometry);
    }
    
    public override void UpdateWithDrawCommand(IDrawCommand drawCommand)
    {
        if (drawCommand.Payload is not LinePayload inputPayload) return;

        var oldPayload = Payload;
        DrawCommand = drawCommand;
        Payload = inputPayload;

        // A line is pure stroke. RequiresBufferRebuild bundles endpoints AND pen, which would rebuild the buffers every
        // frame of a dash-offset animation. Split them: only an ENDPOINT move changes the ribbon geometry (rebuild);
        // a pen-only change (offset/thickness/color/trim) tries a cheap uniform repoint, rebuilding only on a size change.
        var geometryChanged = !oldPayload.LineStart.Equals(inputPayload.LineStart)
                              || !oldPayload.LineEnd.Equals(inputPayload.LineEnd);

        if (geometryChanged)
        {
            var geometry = new LineGeometry(inputPayload.LineStart, inputPayload.LineEnd);
            geometry.ProcessGeometry(GeometryType.Both);
            if (!TryUpdateStroke(inputPayload.Pen, geometry))
                ProcessStrokeData(inputPayload.Pen, geometry);
        }
        else if (!Equals(oldPayload.Pen, inputPayload.Pen) &&
                 !(StrokeRenderer is GpuStrokeRenderComponent gs && gs.TryRepoint(inputPayload.Pen)))
        {
            var geometry = new LineGeometry(inputPayload.LineStart, inputPayload.LineEnd);
            geometry.ProcessGeometry(GeometryType.Both);
            ProcessStrokeData(inputPayload.Pen, geometry);
        }
    }
}

public class RectangleRenderUnit : RenderUnit<RectanglePayload>
{
    // The item-background batch (RectBatchCollector) reads the rect's brush/rect/corners/pen through this to bake it
    // into the instanced draw. See RectBatchEffect.fx.
    public RectanglePayload RectPayload => Payload;

    /// <summary>The GPU texture this rect's brush samples, or null - either the brush is not a textured one, or its
    /// source is still decoding (in which case the next re-render picks it up, the way ImageRenderUnit does).
    /// <para>Lives here because the resource factory does: the textured batch needs the texture but has no business
    /// holding a factory.</para></summary>
    internal ITexture BrushTexture() => TextureBatchCollector.BrushTexture(Payload.Brush, ResourceFactory,
        Payload.DestinationRect.Size, DrawCommand.Component, layers: true);

    // Whether a batch will draw this rect - ASKED OF THE BATCH, never re-stated here. "The batch draws it" means this
    // unit builds ZERO machinery: no tessellation, no geometry/fringe/stroke, no GPU buffers, which is what makes a big
    // virtualized tile grid cheap. Re-stating the rules here is exactly how they drifted: the ellipse collector learned
    // about a stopless mesh brush and its twin here did not, and the mismatch drew garbage.
    private static bool IsSdfBatchable(RectanglePayload p) =>
        RectBatchCollector.WantsBatch(p) || MaterialRectCollector.WantsBatch(p) || CanvasGridCollector.WantsBatch(p) ||
        InkCollector.WantsBatch(p) || CanvasArrowCollector.WantsBatch(p);

    // A rect the GRADIENT SDF batch (GradientRectCollector) will draw: a linear/radial gradient fill, a batchable pen,
    // uniform corners. Like IsSdfBatchable it means "build ZERO per-unit machinery" - the batch's pixel shader draws the
    // gradient + self-AAs. Mirrors GradientRectCollector.CanBatch.
    private static bool IsGradientBatchable(RectanglePayload p) => GradientRectCollector.WantsBatch(p);

    private static bool IsTexBatchable(RectanglePayload p) => TextureBatchCollector.WantsBatch(p);

    public RectangleRenderUnit(IDrawCommand command, RenderUnitContext context) : base(command, context)
    {
        // Batchable rects (solid, gradient or textured) get no per-unit machinery; a rejected one builds it lazily (EnsureMachinery).
        if (IsSdfBatchable(Payload) || IsGradientBatchable(Payload) || IsTexBatchable(Payload)) return;
        BuildMachinery(Payload);
    }

    /// <summary>The BORDER ring, when this rect carries a per-side border and the batch would not take it (a rotated or
    /// sheared world). Its own renderer because a ring and a fill are two meshes in two brushes; the batch draws both
    /// from one instance, and only this fallback has to split them.</summary>
    public UIRenderComponent FrameRenderer { get; private set; }

    // The ring joins the unit's own lifecycle: placed with the body, drawn OVER it (a border sits on top of its own
    // fill), and disposed with it. Missing any of the four is a renderer that draws at last frame's place, or leaks.
    public override void Update(Matrix4x4F transform, Matrix4x4F projection, double renderScale)
    {
        base.Update(transform, projection, renderScale);
        if (FrameRenderer == null) return;
        FrameRenderer.RenderData = DrawCommand?.RenderData ?? FrameRenderer.RenderData;
        FrameRenderer.Update(Place(transform), projection);
    }

    public override void PreRender()
    {
        base.PreRender();
        FrameRenderer?.PreRender();
    }

    public override void Render()
    {
        base.Render();
        FrameRenderer?.Render();
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        FrameRenderer?.Dispose();
        FrameRenderer = null;
        base.Dispose(disposeManagedResources);
    }

    // The per-unit fill/fringe/stroke renderers for a NON-batched rect. Tessellates once here; the buffers themselves are
    // still allocated lazily on first draw (see UIRenderComponent.SetMesh).
    private void BuildMachinery(RectanglePayload payload)
    {
        // A framed rect fills only what the border leaves, and the ring is drawn over it.
        var fillRect = payload.HasFrame ? payload.FrameInnerRect : payload.DestinationRect;
        var fillCorners = payload.HasFrame ? payload.FrameInnerCorners : payload.CornerRadius;
        var g = new RectangleGeometry(fillRect, fillCorners);
        g.ProcessGeometry(GeometryType.Both);
        // The LIVE brush, not its snapshot - see GeometryRenderComponent.Render, which dereferences it on every draw. A
        // gradient spans the whole rect, as the batch spans it, even where a frame takes the edge.
        GeometryRenderer = new GeometryRenderComponent(GraphicsDevice, UIBasicEffect, g.Mesh, payload.LiveBrush, BufferManager, ResourceFactory)
        {
            GradientBox = payload.DestinationRect,
        };
        GeometryRenderer.RenderData = DrawCommand.RenderData;
        GeometryRenderer.Owner = DrawCommand.Component;
        ProcessFillFringe(g, payload.Brush);
        ProcessStrokeData(payload.Pen, g);
        BuildFrame(payload);
    }

    // The ring itself: the outline minus what the fill occupies. Only for the fallback - the batch needs no geometry.
    private void BuildFrame(RectanglePayload payload)
    {
        FrameRenderer?.DeferDispose();
        FrameRenderer = null;
        if (!payload.HasFrame || payload.BorderBrush is null) return;

        var ring = new CombinedGeometry
        {
            GeometryCombineMode = GeometryCombineMode.Exclude,
            Geometry1 = new RectangleGeometry(payload.DestinationRect, payload.CornerRadius),
            Geometry2 = new RectangleGeometry(payload.FrameInnerRect, payload.FrameInnerCorners)
        };
        ring.ProcessGeometry(GeometryType.Both);
        FrameRenderer = new GeometryRenderComponent(GraphicsDevice, UIBasicEffect, ring.Mesh, payload.LiveBorderBrush, BufferManager, ResourceFactory)
        {
            RenderData = DrawCommand.RenderData,
            Owner = DrawCommand.Component,
            DepthTest = Context.DepthTest
        };
    }

    // The item-background batch reads the fill opacity here: a batchable rect has no GeometryRenderer to carry RenderData.
    public double FillOpacity => DrawCommand?.RenderData?.Opacity ?? 1.0;

    /// <summary>The body exists but no longer describes the payload, because the rect went back to being batchable and
    /// its updates stopped maintaining it. Not disposed - the retained op stream may still name it, and freeing a
    /// renderer out from under a frame in flight is a class of bug we have paid for before - just left behind until
    /// something actually needs to draw it again.</summary>
    private bool _machineryStale;

    // A batchable rect the batch REJECTED this frame (rotated/sheared world, or the instance buffer overflowed) must draw
    // itself, so build its BODY on demand. No fringe: it would need a PreRender we've already passed this frame; the body
    // self-fills its buffer in Render.
    public void EnsureMachinery()
    {
        if (GeometryRenderer != null && !_machineryStale) return;

        var fillRect = Payload.HasFrame ? Payload.FrameInnerRect : Payload.DestinationRect;
        var fillCorners = Payload.HasFrame ? Payload.FrameInnerCorners : Payload.CornerRadius;
        var g = new RectangleGeometry(fillRect, fillCorners);
        g.ProcessGeometry(GeometryType.Both);

        // Refresh in place when a body is already there: the same mesh update the non-batchable path does, so a rect that
        // comes back to this path after a spell in the batch draws its CURRENT shape rather than the one it wore when it
        // was last rejected.
        if (GeometryRenderer is GeometryRenderComponent existing)
        {
            existing.UpdateGeometry(g.Mesh);
            existing.Background = Payload.LiveBrush;
            existing.GradientBox = Payload.DestinationRect;
        }
        else
        {
            GeometryRenderer = new GeometryRenderComponent(GraphicsDevice, UIBasicEffect, g.Mesh, Payload.LiveBrush, BufferManager, ResourceFactory)
            {
                GradientBox = Payload.DestinationRect,
            };
        }

        GeometryRenderer.RenderData = DrawCommand.RenderData;
        GeometryRenderer.Owner = DrawCommand.Component;
        BuildFrame(Payload);
        _machineryStale = false;
        _bodyOnly = true;
    }

    // The body EnsureMachinery built - no fringe, no stroke: a rect that stops being batchable builds all of it.
    private bool _bodyOnly;

    /// <summary>Builds everything this rect draws itself with - body, fringe, stroke, frame - when no batch takes it now
    /// though it was built for one: its brush became one no batch records, with nothing recorded again. Runs in the walk,
    /// so what it builds is placed and filled at once.</summary>
    public void EnsureOwnDrawing(Matrix4x4F transform, Matrix4x4F projection, double renderScale)
    {
        if (IsSdfBatchable(Payload) || IsGradientBatchable(Payload) || IsTexBatchable(Payload) ||
            (GeometryRenderer != null && !_machineryStale && !_bodyOnly))
        {
            return;
        }

        GeometryRenderer?.DeferDispose();
        GeometryRenderer = null;
        BuildMachinery(Payload);
        _machineryStale = false;
        _bodyOnly = false;
        PrepareBuiltLate(transform, projection, renderScale);
    }

    public override void UpdateWithDrawCommand(IDrawCommand drawCommand)
    {
        if (drawCommand.Payload is not RectanglePayload inputPayload) return;

        // Batchable rect: just repoint, even if a body exists (a full buffer once forced one); the body is kept but marked
        // stale for EnsureMachinery.
        if (IsSdfBatchable(inputPayload) || IsGradientBatchable(inputPayload) || IsTexBatchable(inputPayload))
        {
            DrawCommand = drawCommand;
            Payload = inputPayload;
            if (GeometryRenderer != null) _machineryStale = true;

            // The fringe is the batch's job now (it self-AAs), and a per-tile fringe rebuilt on every resize was the OOM.
            FillFringeRenderer?.DeferDispose();
            FillFringeRenderer = null;
            return;
        }

        // Not batchable and no body yet, or only the body a rejected frame built: build all of it.
        if (GeometryRenderer == null || _bodyOnly)
        {
            DrawCommand = drawCommand;
            Payload = inputPayload;
            GeometryRenderer?.DeferDispose();
            _bodyOnly = false;
            _machineryStale = false;
            BuildMachinery(inputPayload);
            return;
        }

        // Machinery exists and the rect genuinely needs it: update it incrementally. Whatever staleness it carried from a
        // spell in the batch is settled here, since everything below is written from the CURRENT payload.
        _machineryStale = false;
        var oldPen = Payload.Pen;
        var oldBrush = Payload.Brush;
        var rebuild = Payload.RequiresBufferRebuild(inputPayload);

        var rectangleGeometry = new RectangleGeometry(inputPayload.DestinationRect, inputPayload.CornerRadius);
        if (rebuild)
        {
            rectangleGeometry.ProcessGeometry(GeometryType.Both);
            ((GeometryRenderComponent)GeometryRenderer).UpdateGeometry(rectangleGeometry.Mesh);
        }
        ((GeometryRenderComponent)GeometryRenderer).Background = inputPayload.LiveBrush;
        ((GeometryRenderComponent)GeometryRenderer).GradientBox = inputPayload.DestinationRect;
        DrawCommand = drawCommand;
        Payload = inputPayload;
        GeometryRenderer.RenderData = DrawCommand.RenderData;
        GeometryRenderer.Owner = DrawCommand.Component;

        // Fringe: skip for a batchable rect (the batch self-AAs, and a per-tile fringe rebuilt on resize is the OOM);
        // drop a stale one. Otherwise follow the fill.
        if (IsSdfBatchable(inputPayload) || IsGradientBatchable(inputPayload) || IsTexBatchable(inputPayload))
        {
            FillFringeRenderer?.DeferDispose();
            FillFringeRenderer = null;
        }
        else
        {
            UpdateFillFringe(rectangleGeometry, inputPayload.Brush, rebuild, !Equals(oldBrush, inputPayload.Brush));
        }

        // Stroke: geometry change -> full rebuild; pen-only change -> try a cheap uniform repoint (animation), else
        // rebuild (process the geometry first, since it wasn't processed in the non-rebuild branch).
        if (rebuild)
        {
            if (!TryUpdateStroke(inputPayload.Pen, rectangleGeometry))
                ProcessStrokeData(inputPayload.Pen, rectangleGeometry);
        }
        else if (!Equals(oldPen, inputPayload.Pen) &&
                 !(StrokeRenderer is GpuStrokeRenderComponent gs && gs.TryRepoint(inputPayload.Pen)))
        {
            rectangleGeometry.ProcessGeometry(GeometryType.Both);
            ProcessStrokeData(inputPayload.Pen, rectangleGeometry);
        }
    }
}

public class EllipseRenderUnit : RenderUnit<EllipsePayload>
{
    // The ellipse SDF batch (EllipseBatchCollector) reads the payload through this to bake it into the instanced draw.
    public EllipsePayload EllipsePayload => Payload;

    // The batch reads the fill opacity here: a batchable ellipse has no GeometryRenderer to carry RenderData.
    public double FillOpacity => DrawCommand?.RenderData?.Opacity ?? 1.0;

    /// <summary>The GPU texture this ellipse's brush samples, or null - see the rect's twin; both defer to the batch.</summary>
    internal ITexture BrushTexture() => TextureBatchCollector.BrushTexture(Payload.Brush, ResourceFactory,
        Payload.DestinationRect.Size, DrawCommand.Component, layers: true);

    // An ellipse the SDF batch will draw (solid fill, no pen, FULL ellipse): the batch shader reconstructs it from an
    // implicit field and self-anti-aliases, so this unit needs NO tessellated body and NO AA fringe. Building them per
    // ellipse is pure waste (and their per-unit GPU buffers are exactly what strained device memory). Mirrors
    // EllipseBatchCollector.CanBatch so "no machinery built" == "the batch will draw it".
    private static bool IsSdfBatchable(EllipsePayload p) =>
        EllipseBatchCollector.WantsBatch(p) || MaterialRectCollector.WantsBatchEllipse(p);

    // A full ellipse the GRADIENT ellipse SDF batch will draw (linear/radial gradient fill). Like IsSdfBatchable it means
    // "build ZERO per-unit machinery". Mirrors GradientEllipseCollector.CanBatch.
    private static bool IsGradientBatchable(EllipsePayload p) => GradientEllipseCollector.WantsBatch(p);

    // A full ellipse with a PROCEDURAL pattern/noise fill routes into the pattern SDF batch (self-AA) - like the solid/
    // gradient cases, build ZERO per-unit machinery. Mirrors PatternRectCollector.CanBatchEllipse.
    private static bool IsPatternBatchable(EllipsePayload p) => PatternRectCollector.WantsBatchEllipse(p);

    // A full ellipse whose fill is SAMPLED from a texture routes into the textured SDF batch - again, ZERO per-unit
    // machinery. Mirrors TextureBatchCollector.CanBatchEllipse.
    private static bool IsTexBatchable(EllipsePayload p) => TextureBatchCollector.WantsBatchEllipse(p);

    public EllipseRenderUnit(IDrawCommand command, RenderUnitContext context) : base(command, context)
    {
        // A batchable ellipse is drawn ENTIRELY by the SDF batch (resolution-independent, self-AA) - build ZERO per-unit
        // machinery: no tessellation, no geometry/fringe/stroke, no GPU buffers. The rare rejected case (rotated/sheared
        // world, or per-frame overflow) builds its body lazily in Render via EnsureMachinery. A gradient fill routes to
        // the gradient ellipse batch, also machinery-free.
        if (IsSdfBatchable(Payload) || IsGradientBatchable(Payload) || IsPatternBatchable(Payload) || IsTexBatchable(Payload)) return;
        BuildMachinery(Payload);
    }

    // The per-unit tessellated fill/fringe/stroke for a NON-batched ellipse (a sector/arc, a stroked or gradient ellipse).
    private void BuildMachinery(EllipsePayload payload)
    {
        var g = EllipseShape(payload);
        g.ProcessGeometry(GeometryType.Both);
        // The LIVE brush, not its snapshot - see GeometryRenderComponent.Render, which dereferences it on every draw.
        GeometryRenderer = new GeometryRenderComponent(GraphicsDevice, UIBasicEffect, g.Mesh, payload.LiveBrush, BufferManager, ResourceFactory)
        {
            GradientBox = payload.DestinationRect,
        };
        GeometryRenderer.RenderData = DrawCommand.RenderData;
        GeometryRenderer.Owner = DrawCommand.Component;
        ProcessFillFringe(g, payload.Brush);
        ProcessStrokeData(payload.Pen, g);
        _ownDrawing = true;
    }

    // Whether the body, fringe and stroke are all built, rather than the body alone EnsureMachinery makes.
    private bool _ownDrawing;

    // A batchable ellipse the batch REJECTED this frame (rotated/sheared world, or overflow) must draw itself, so build
    // its BODY on demand. No fringe (its PreRender is already past this frame); the body self-fills its buffer in Render.
    public void EnsureMachinery()
    {
        if (GeometryRenderer != null) return;
        var g = EllipseShape(Payload);
        g.ProcessGeometry(GeometryType.Both);
        GeometryRenderer = new GeometryRenderComponent(GraphicsDevice, UIBasicEffect, g.Mesh, Payload.LiveBrush, BufferManager, ResourceFactory)
        {
            GradientBox = Payload.DestinationRect,
        };
        GeometryRenderer.RenderData = DrawCommand.RenderData;
        GeometryRenderer.Owner = DrawCommand.Component;
        _ownDrawing = false;
    }

    /// <summary>Builds everything this ellipse draws itself with when no batch takes it now though it was built for one -
    /// see the rect's twin.</summary>
    public void EnsureOwnDrawing(Matrix4x4F transform, Matrix4x4F projection, double renderScale)
    {
        if (IsSdfBatchable(Payload) || IsGradientBatchable(Payload) || IsPatternBatchable(Payload) ||
            IsTexBatchable(Payload) || (GeometryRenderer != null && _ownDrawing))
        {
            return;
        }

        GeometryRenderer?.DeferDispose();
        GeometryRenderer = null;
        BuildMachinery(Payload);
        PrepareBuiltLate(transform, projection, renderScale);
    }

    /// <summary>The shape this ellipse actually is. A RING is the band between the outer shape and the inner one - the
    /// tessellated twin of what the batch does by subtracting the field's own inward offset. Both cut a band with RADIAL
    /// ends (see EllipseBatchCollector's cut bake), which is the one closing where the two constructions agree exactly.
    /// The band is drawn as the outline it is - out along the outer arc, back along the inner - never cut from a sector
    /// by a boolean, whose edges the two sectors share.</summary>
    private static Geometry EllipseShape(EllipsePayload payload)
    {
        var outer = new EllipseGeometry(payload.DestinationRect, payload.StartAngle, payload.SweepAngle, payload.EllipseType);
        // A ring swept through nothing is nothing: the empty sector says so without cutting one nothing from another.
        if (!payload.HasRing || payload.Span.IsEmpty) return outer;

        var t = payload.RingThickness;
        var inner = payload.DestinationRect.Deflate(new Thickness(t));
        // A band thicker than the shape leaves no hole at all - and an inner rect turned inside out would tessellate to
        // nonsense, so it is the solid shape that answers there.
        if (inner.Width <= 0 || inner.Height <= 0) return outer;

        // Outlined the way it was swept, where a dash or a trim along it begins and goes; the band itself is the same.
        return RingBand(payload.DestinationRect, inner, payload.StartAngle, payload.SweepAngle);
    }

    // Degrees of an arc between its points: a ring's arcs as smooth as the ellipse's own, whatever their sweep.
    private const double RingStepDegrees = 5;

    private static Geometry RingBand(Rect outer, Rect inner, double start, double sweep)
    {
        var steps = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweep) / RingStepDegrees));
        var band = new StreamGeometry { FillRule = FillRule.EvenOdd };
        var figures = band.Open();
        if (Math.Abs(sweep) >= 360)
        {
            // A whole turn: the outer ring and the inner, the hole between them by the even-odd rule.
            // The last point of a whole turn is its first: the figure closes on it instead.
            figures.BeginFigure(ArcPoint(outer, start), true, true)
                .PolylineLineTo(Arc(outer, start, sweep, steps).Skip(1).Take(steps - 1));
            figures.BeginFigure(ArcPoint(inner, start), true, true)
                .PolylineLineTo(Arc(inner, start, sweep, steps).Skip(1).Take(steps - 1));
            return band;
        }

        var back = Arc(inner, start, sweep, steps);
        back.Reverse();
        figures.BeginFigure(ArcPoint(outer, start), true, true)
            .PolylineLineTo(Arc(outer, start, sweep, steps).Skip(1).Concat(back));
        return band;
    }

    // Points along the ellipse in rect from start through sweep degrees, clockwise on the screen and a negative sweep
    // counterclockwise, as EllipseGeometry measures its sectors.
    private static List<Vector2<double>> Arc(Rect rect, double start, double sweep, int steps)
    {
        var points = new List<Vector2<double>>(steps + 1);
        for (var i = 0; i <= steps; i++)
        {
            points.Add(ArcPoint(rect, start + sweep * i / steps));
        }

        return points;
    }

    private static Vector2<double> ArcPoint(Rect rect, double degrees)
    {
        var angle = double.DegreesToRadians(degrees);
        return new Vector2<double>(rect.Center.X + rect.Width / 2 * Math.Cos(angle),
            rect.Center.Y + rect.Height / 2 * Math.Sin(angle));
    }

    public override void UpdateWithDrawCommand(IDrawCommand drawCommand)
    {
        if (drawCommand.Payload is not EllipsePayload inputPayload) return;

        // Fast path: no machinery (a batchable ellipse). Just repoint payload/command - NO tessellation, NO buffers.
        // Build machinery only if it is now non-batchable (gained a pen, a gradient fill, or became a sector).
        if (GeometryRenderer == null)
        {
            DrawCommand = drawCommand;
            Payload = inputPayload;
            if (!IsSdfBatchable(inputPayload) && !IsGradientBatchable(inputPayload)
                && !IsPatternBatchable(inputPayload) && !IsTexBatchable(inputPayload)) BuildMachinery(inputPayload);
            return;
        }

        // Machinery exists (a non-batchable ellipse, or a kept fallback body): update it incrementally.
        var oldPen = Payload.Pen;
        var oldBrush = Payload.Brush;
        var rebuild = Payload.RequiresBufferRebuild(inputPayload);

        var ellipseGeometry = EllipseShape(inputPayload);
        if (rebuild)
        {
            ellipseGeometry.ProcessGeometry(GeometryType.Both);
            ((GeometryRenderComponent)GeometryRenderer).UpdateGeometry(ellipseGeometry.Mesh);
        }
        ((GeometryRenderComponent)GeometryRenderer).Background = inputPayload.LiveBrush;
        ((GeometryRenderComponent)GeometryRenderer).GradientBox = inputPayload.DestinationRect;
        DrawCommand = drawCommand;
        Payload = inputPayload;
        GeometryRenderer.RenderData = drawCommand.RenderData;

        // Fringe: skip for a batchable ellipse (the batch self-AAs); drop a stale one. Otherwise follow the fill.
        if (IsSdfBatchable(inputPayload) || IsGradientBatchable(inputPayload))
        {
            FillFringeRenderer?.DeferDispose();
            FillFringeRenderer = null;
        }
        else
        {
            UpdateFillFringe(ellipseGeometry, inputPayload.Brush, rebuild, !Equals(oldBrush, inputPayload.Brush));
        }

        // Stroke: geometry change -> full rebuild; pen-only change -> try a cheap uniform repoint (animation), else
        // rebuild (process the geometry first, since it wasn't processed in the non-rebuild branch).
        if (rebuild)
        {
            if (!TryUpdateStroke(inputPayload.Pen, ellipseGeometry))
                ProcessStrokeData(inputPayload.Pen, ellipseGeometry);
        }
        else if (!Equals(oldPen, inputPayload.Pen) &&
                 !(StrokeRenderer is GpuStrokeRenderComponent gs && gs.TryRepoint(inputPayload.Pen)))
        {
            ellipseGeometry.ProcessGeometry(GeometryType.Both);
            ProcessStrokeData(inputPayload.Pen, ellipseGeometry);
        }
    }
}

public class ImageRenderUnit : RenderUnit<ImagePayload>
{
    public ImageRenderUnit(IDrawCommand command, RenderUnitContext context) : base(command, context)
    {
        // ITS CORNERS TOO. They were left off here and applied only by UpdateWithDrawCommand, so a picture with
        // rounded corners was built square and stayed square until something else made it rebuild - which for a
        // picture that is placed once and never touched is never.
        var rectangleGeometry = new RectangleGeometry(Payload.DestinationRect, Payload.CornerRadius);
        // Generate the quad's vertices (every other render unit does this in its ctor too). Without it the mesh is
        // empty -> the component's VertexBuffer is null -> UIRenderComponent.Render early-returns and the image is
        // never drawn (this is why images never appeared while text/solid shapes did).
        rectangleGeometry.ProcessGeometry(GeometryType.Solid);
        RemapSourceUv(rectangleGeometry.Mesh, Payload.SourceUv);
        if (Payload.Image is BitmapSource bitmapImage)
        {
            // Null when the image's async decode hasn't produced pixels yet - the unit draws nothing this frame and
            // UpdateWithDrawCommand retries on the next re-render (Render() itself is null-tolerant).
            GeometryRenderer = CreateImageRenderer(rectangleGeometry.Mesh, bitmapImage);
            if (GeometryRenderer != null) GeometryRenderer.RenderData = DrawCommand.RenderData;
        }
    }

    // A mosaic tile samples just its normalized sub-rect of the shared photo: squeeze the quad's 0..1 UVs into it.
    private static void RemapSourceUv(Adamantium.Graphics.Core.Models.Mesh mesh, Rect? sourceUv)
    {
        if (sourceUv is not { } src || mesh?.UV0 == null || mesh.UV0.Length == 0) return;
        var uvs = new Vector2F[mesh.UV0.Length];
        for (var i = 0; i < uvs.Length; i++)
        {
            var uv = mesh.UV0[i];
            uvs[i] = new Vector2F((float)(src.X + uv.X * src.Width), (float)(src.Y + uv.Y * src.Height));
        }
        mesh.SetUVs(0, uvs);
    }

    // BitmapSource (not just BitmapImage) so SharedSurfaceImage / RenderTargetImage also render. A live shared
    // surface (universe→panel) is sampled through a copy made on its Produce/Consume timeline (see
    // ImageRenderComponent.SharedSource/PreRender); a regular bitmap is sampled directly.
    private ImageRenderComponent CreateImageRenderer(Adamantium.Graphics.Core.Models.Mesh mesh, BitmapSource image)
    {
        // An animated source draws from its FRAME-ARRAY texture (all frames as layers, built once); the payload says
        // which layer. The array is built OFF this thread, so until it exists the animation draws its current frame the
        // single-image way - a frame late at worst, instead of a frozen app while ~400 MB is decoded and uploaded here.
        var layer = Payload.FrameLayer;
        ITexture texture = null;
        ITexture palette = null;
        if (layer.HasValue && image is BitmapImage animated)
        {
            animated.RequestFrameArrayTexture(ResourceFactory);
            texture = animated.FrameArrayTexture;
            palette = animated.FramePalette;
            if (texture == null) layer = null;
        }
        SharedSurfaceImage live = null;
        if (image is SharedSurfaceImage recorded) texture = recorded.HoldImport(ResourceFactory, out live);
        else texture ??= image.GetOrCreateTexture(ResourceFactory);
        if (texture == null) return null;   // decode still pending - no texture yet, draw nothing until a re-render
        var component = new ImageRenderComponent(GraphicsDevice, UIBasicEffect, mesh, texture, BufferManager)
        {
            Image = image,
            FrameLayer = layer,
            FramePalette = layer.HasValue ? palette : null
        };
        // A live shared surface (universe→panel): sample its frame copy, so the sample never races the producer's
        // write (see ImageRenderComponent.PreRender). Composited with the default AlphaBlend so the panel's Opacity
        // controls translucency; the producer now publishes an opaque frame (alpha=1, see RenderingService.BeginDraw)
        // so at Opacity=1 it is fully solid.
        if (live != null)
        {
            component.SharedSource = texture as Adamantium.Graphics.SharedSurface;
            component.SharedImage = live;
            // Never the surface itself: its frame copy, or nothing until a frame is copied.
            component.Texture = component.SharedSource?.FrameCopy;
        }
        return component;
    }

    public override void UpdateWithDrawCommand(IDrawCommand drawCommand)
    {
        if (drawCommand.Payload is not ImagePayload inputPayload) return;

        var rectangleGeometry = new RectangleGeometry(inputPayload.DestinationRect, inputPayload.CornerRadius);
        if (Payload.RequiresBufferRebuild(inputPayload))
        {
            rectangleGeometry.ProcessGeometry(GeometryType.Both);
            RemapSourceUv(rectangleGeometry.Mesh, inputPayload.SourceUv);
            GeometryRenderer?.DeferDispose();
            if (inputPayload.Image is BitmapSource bitmapImage)
            {
                GeometryRenderer = CreateImageRenderer(rectangleGeometry.Mesh, bitmapImage);
            }
        }
        else if (GeometryRenderer == null && inputPayload.Image is BitmapSource pendingImage)
        {
            // The unit was built while the image's async decode was still running (no texture -> no renderer).
            // The pixels are usually in by the time the tile re-renders - build the renderer now.
            rectangleGeometry.ProcessGeometry(GeometryType.Both);
            RemapSourceUv(rectangleGeometry.Mesh, inputPayload.SourceUv);
            GeometryRenderer = CreateImageRenderer(rectangleGeometry.Mesh, pendingImage);
        }

        DrawCommand = drawCommand;
        Payload = inputPayload;

        // A new animation frame is ONLY this: the layer the shader samples. No rebuild, no upload - which is the whole
        // point of keeping the frames as layers of one texture.
        if (GeometryRenderer is ImageRenderComponent imageComponent)
        {
            // The layer number may only be handed to a component that actually HOLDS the frame array - its presence is
            // what selects the array pass. Setting it on a component built over a single texture made that texture be
            // drawn as if it were an array, which wedged the GPU. Switching between the two means rebuilding: either the
            // array has just finished building (the animation was on the single-image fallback), or it is gone again.
            var componentOnArray = imageComponent.FrameLayer.HasValue;
            var wantsArray = inputPayload.FrameLayer.HasValue
                             && inputPayload.Image is BitmapImage { FrameArrayTexture: not null };

            if (componentOnArray == wantsArray)
            {
                if (componentOnArray) imageComponent.FrameLayer = inputPayload.FrameLayer;   // same texture, new frame
            }
            else
            {
                rectangleGeometry.ProcessGeometry(GeometryType.Both);
                RemapSourceUv(rectangleGeometry.Mesh, inputPayload.SourceUv);
                GeometryRenderer.DeferDispose();
                GeometryRenderer = CreateImageRenderer(rectangleGeometry.Mesh, (BitmapSource)inputPayload.Image);
            }
        }

        GeometryRenderer?.RenderData = drawCommand.RenderData;
    }
}

public class TextRenderUnit : RenderUnit<TextPayload>
{
    private const int LongFrom = 2048;

    private RectangleF? _band;
    private bool _drawnByCopies;

    // The slots of the block's chain of glyph effects in the cache's transform table: the head first, then one an effect.
    internal List<int> EffectSlots { get; set; }

    // The slot of each effect's clip, beside it in EffectSlots; -1 for an effect that clips nothing.
    internal List<int> EffectClipSlots { get; set; }

    // The text batch aggregator (RenderCache) reaches the block's TextLayout / params / foreground / FontRenderer
    // through this. Null only transiently before the component is built.
    public TextRenderComponent TextComponent => GeometryRenderer as TextRenderComponent;

    internal bool HasBand => _band != null;

    private bool _drawsEffectsOnly;

    /// <summary>Whether the block draws its glyphs' effects alone - outlines, shadows, glows, reflections - its glyphs left
    /// out: a snapshot a print lays under the text it draws as vector. Set by a snapshot's cache once it has built its
    /// units (RenderCache.SetContent); a window's cache never sets it.</summary>
    internal bool DrawsEffectsOnly
    {
        get => _drawsEffectsOnly;
        set
        {
            if (_drawsEffectsOnly == value || TextComponent == null)
            {
                _drawsEffectsOnly = value;
                return;
            }

            _drawsEffectsOnly = value;
            Freeze(Payload.TextLayout.BuildGlyphRun(GraphicsDevice, Within(Payload, _band)));
        }
    }

    // The run the batch bakes from: all of it, or its effects alone.
    private void Freeze(Adamantium.Graphics.Fonts.FrozenGlyphRun run) =>
        TextComponent.GlyphRun = _drawsEffectsOnly ? run.EffectsOnly() : run;

    /// <summary>Rebuilds the band of glyphs kept when the shown part of the text has left it. <paramref name="place"/>
    /// is where the text is drawn now - its placement's newest matrix over its element's world - not
    /// <see cref="RenderUnit{TPayload}.Place(Matrix4x4F)"/>, whose copy of the placement a batched text does not
    /// refresh while it pans.</summary>
    internal bool FitBand(Matrix4x4F place, Rect shown, Rect band)
    {
        if (_band is not { } held)
        {
            return false;
        }

        var toLayout = Matrix4x4F.Invert(place);
        var visible = ToLayout(shown, toLayout);
        if (!(visible.Width > 0) || !(visible.Height > 0) || held.Contains(visible))
        {
            return false;
        }

        Rebuild(ToLayout(band, toLayout));
        return true;
    }

    internal void BuildWhole()
    {
        _drawnByCopies = true;
        if (_band != null)
        {
            Rebuild(null);
        }
    }

    private RectangleF ToLayout(Rect world, Matrix4x4F toLayout)
    {
        var local = world.TransformToAABB(toLayout);
        var area = Payload.TextRenderingParameters.TextArea;
        return new RectangleF((float)(local.X - area.X), (float)(local.Y - area.Y), (float)local.Width, (float)local.Height);
    }

    private void Rebuild(RectangleF? band)
    {
        _band = band;
        if (TextComponent != null)
        {
            Freeze(Payload.TextLayout.BuildGlyphRun(GraphicsDevice, Within(Payload, band)));
        }
    }

    private RectangleF? BandFor(TextPayload payload)
    {
        _band = payload.TextLayout.GlyphCount < LongFrom || _drawnByCopies || payload.Effects.Count > 0
            ? null
            : _band ?? default(RectangleF);
        return Within(payload, _band);
    }

    // The band, inside the part of the layout the payload draws.
    private static RectangleF? Within(TextPayload payload, RectangleF? band) => payload.Window is { } window
        ? band is { } shown ? RectangleF.Intersect(shown, window) : window
        : band;

    /// <summary>Letters this block was waiting on have landed in the atlas: lay its quads out again and re-freeze the
    /// glyph run the batch bakes from. Costs nothing for a block whose glyphs were all there (the version check), which
    /// is every block after the first frames of a new tab.</summary>
    /// <returns>Whether letters actually landed - the caller has to know, because a frame that replays the recorded
    /// stream would draw the run as it was: empty.</returns>
    public bool RefreshGlyphsIfArrived()
    {
        // The unit's own run: blocks drawing frames of one layout build it at their own times.
        if (Payload?.TextLayout is not { } layout || TextComponent?.GlyphRun is not { IsStale: true }) return false;

        // The batch reads this run when it bakes the unit: the cache patches the unit with it, nothing is recorded again.
        var run = layout.BuildGlyphRun(GraphicsDevice, Within(Payload, _band));
        if (TextComponent != null) Freeze(run);
        return true;
    }

    /// <summary>Re-reads the block's brushes from the payload before a paint patch, since inherited recolors never
    /// re-record the block.</summary>
    internal void RefreshColors()
    {
        if (TextComponent is not { } tc) return;

        var background = Payload.Background;
        var foreground = Payload.Foreground;
        var stroke = Payload.Stroke;
        // Between changes a brush hands out the SAME snapshot instance, so an unchanged block costs three reference
        // compares.
        if (Equals(tc.Background, background) && Equals(tc.Foreground, foreground) && Equals(tc.Stroke, stroke)) return;

        tc.UpdateColors(background, foreground, stroke);
    }

    public TextRenderUnit(IDrawCommand command, RenderUnitContext context) : base(command, context)
    {
        var run = Payload.TextLayout.BuildGlyphRun(GraphicsDevice, BandFor(Payload));
        GeometryRenderer = new TextRenderComponent(GraphicsDevice,
            UIBasicEffect,
            ResourceFactory.GetFontRenderer(GraphicsDevice),
            Payload.TextLayout,
            Payload.TextRenderingParameters,
            Payload.Background,
            Payload.Foreground,
            Payload.Stroke,
            BufferManager);
        GeometryRenderer.RenderData = DrawCommand.RenderData;
        GeometryRenderer.Owner = DrawCommand.Component;
        Freeze(run);   // freeze the shaped glyphs for the render-thread batch bake
    }

    public override void UpdateWithDrawCommand(IDrawCommand drawCommand)
    {
        if (drawCommand.Payload is not TextPayload inputPayload) return;

        if (Payload.RequiresBufferRebuild(inputPayload))
        {
            var run = inputPayload.TextLayout.BuildGlyphRun(GraphicsDevice, BandFor(inputPayload));   // re-upload the (re-shaped) glyph buffer either way

            // The same (re-shaped-in-place) layout drawn with the same params: keep the component, and its glyph buffer -
            // the live-text (counters/clocks) and recycled-list-row fast path.
            if (GeometryRenderer is TextRenderComponent reuse
                && Payload.TextLayout == inputPayload.TextLayout
                && Equals(Payload.TextRenderingParameters, inputPayload.TextRenderingParameters))
            {
                reuse.UpdateColors(inputPayload.Background, inputPayload.Foreground, inputPayload.Stroke);
            }
            else
            {
                GeometryRenderer?.DeferDispose();
                GeometryRenderer = new TextRenderComponent(GraphicsDevice,
                    UIBasicEffect,
                    ResourceFactory.GetFontRenderer(GraphicsDevice),
                    inputPayload.TextLayout,
                    inputPayload.TextRenderingParameters,
                    inputPayload.Background,
                    inputPayload.Foreground,
                    inputPayload.Stroke,
                    BufferManager);
            }
            // Glyphs were re-shaped in place (reuse) or a new component was built - refresh the frozen snapshot either way.
            Freeze(run);
        }
        else if (!Equals(Payload.Background, inputPayload.Background) ||
                 !Equals(Payload.Foreground, inputPayload.Foreground) ||
                 !Equals(Payload.Stroke, inputPayload.Stroke))
        {
            // Layout unchanged - only the colors differ (RequiresBufferRebuild ignores colors). Compared against the old
            // Payload, before reassign.
            ((TextRenderComponent)GeometryRenderer).UpdateColors(
                inputPayload.Background, inputPayload.Foreground, inputPayload.Stroke);
        }

        DrawCommand = drawCommand;
        Payload = inputPayload;
        GeometryRenderer.RenderData = drawCommand.RenderData;
    }
}
/// <summary>The render unit for a REGULAR POLYGON. Batchable ones build NOTHING - the SDF pass reconstructs the shape
/// from its distance field and self-anti-aliases - so a board full of chevrons costs one draw and no GPU buffers. The
/// rejected case (a rotated or sheared world, or a per-frame overflow) tessellates on demand, exactly as the rect and
/// ellipse units do.</summary>
public class RegularPolygonRenderUnit : RenderUnit<RegularPolygonPayload>
{
    public RegularPolygonPayload PolygonPayload => Payload;

    public double FillOpacity => DrawCommand?.RenderData?.Opacity ?? 1.0;

    private FrozenMesh _haloMesh;

    private static bool IsSdfBatchable(RegularPolygonPayload p) =>
        RegularPolygonCollector.WantsBatch(p) || GradientRectCollector.WantsBatchPolygon(p) ||
        PatternRectCollector.WantsBatchPolygon(p) || TextureBatchCollector.WantsBatchPolygon(p) ||
        MaterialRectCollector.WantsBatchPolygon(p);

    internal ITexture BrushTexture() => TextureBatchCollector.BrushTexture(Payload.Brush, ResourceFactory,
        Payload.DestinationRect.Size, DrawCommand.Component, layers: true);

    /// <summary>The shared distance field an aura or shadow on this polygon reads, tessellated on demand; null when there
    /// is no boundary.</summary>
    internal ITexture HaloField(out Rect localBounds, out double range)
    {
        localBounds = default;
        range = 0;

        if (_haloMesh == null)
        {
            var g = PolygonShape(Payload);
            g.ProcessGeometry(GeometryType.Both);
            _haloMesh = FrozenMesh.From(g);
        }

        if (_haloMesh is not { HasPoints: true }) return null;

        localBounds = _haloMesh.Bounds;
        return Context.HaloFields.GetOrCreate(_haloMesh, ResourceFactory, out range);
    }

    public RegularPolygonRenderUnit(IDrawCommand command, RenderUnitContext context) : base(command, context)
    {
        if (IsSdfBatchable(Payload)) return;
        BuildMachinery(Payload);
    }

    private void BuildMachinery(RegularPolygonPayload payload)
    {
        var g = PolygonShape(payload);
        g.ProcessGeometry(GeometryType.Both);
        // The LIVE brush, not its snapshot - see GeometryRenderComponent.Render, which dereferences it on every draw.
        GeometryRenderer = new GeometryRenderComponent(GraphicsDevice, UIBasicEffect, g.Mesh, payload.LiveBrush, BufferManager, ResourceFactory)
        {
            GradientBox = payload.DestinationRect,
        };
        GeometryRenderer.RenderData = DrawCommand.RenderData;
        GeometryRenderer.Owner = DrawCommand.Component;
        ProcessFillFringe(g, payload.Brush);
        ProcessStrokeData(payload.Pen, g);
        _ownDrawing = true;
    }

    // Whether the body, fringe and stroke are all built, rather than the body alone EnsureMachinery makes.
    private bool _ownDrawing;

    private static Geometry PolygonShape(RegularPolygonPayload payload) =>
        RegularPolygonGeometry.Build(payload.DestinationRect, payload.Corners, payload.StartAngle, payload.RingThickness);

    // A batchable polygon the batch REJECTED this frame must draw itself, so build its BODY on demand.
    public void EnsureMachinery()
    {
        if (GeometryRenderer != null) return;
        var g = PolygonShape(Payload);
        g.ProcessGeometry(GeometryType.Both);
        GeometryRenderer = new GeometryRenderComponent(GraphicsDevice, UIBasicEffect, g.Mesh, Payload.LiveBrush, BufferManager, ResourceFactory)
        {
            GradientBox = Payload.DestinationRect,
        };
        GeometryRenderer.RenderData = DrawCommand.RenderData;
        GeometryRenderer.Owner = DrawCommand.Component;
        _ownDrawing = false;
    }

    /// <summary>Builds everything this polygon draws itself with when no batch takes it now though it was built for one -
    /// see the rect's twin.</summary>
    public void EnsureOwnDrawing(Matrix4x4F transform, Matrix4x4F projection, double renderScale)
    {
        if (IsSdfBatchable(Payload) || (GeometryRenderer != null && _ownDrawing))
        {
            return;
        }

        GeometryRenderer?.DeferDispose();
        GeometryRenderer = null;
        BuildMachinery(Payload);
        PrepareBuiltLate(transform, projection, renderScale);
    }

    public override void UpdateWithDrawCommand(IDrawCommand drawCommand)
    {
        if (drawCommand.Payload is not RegularPolygonPayload inputPayload) return;

        // A different shape is a different field: drop the baked one so a band re-reads the polygon it now wraps.
        if (Payload.RequiresBufferRebuild(inputPayload)) _haloMesh = null;

        // Fast path: no machinery (a batchable polygon) - just repoint payload/command, no tessellation, no buffers.
        if (GeometryRenderer == null)
        {
            DrawCommand = drawCommand;
            Payload = inputPayload;
            if (!IsSdfBatchable(inputPayload)) BuildMachinery(inputPayload);
            return;
        }

        var rebuild = Payload.RequiresBufferRebuild(inputPayload);
        var geometry = PolygonShape(inputPayload);
        if (rebuild)
        {
            geometry.ProcessGeometry(GeometryType.Both);
            ((GeometryRenderComponent)GeometryRenderer).UpdateGeometry(geometry.Mesh);
        }

        ((GeometryRenderComponent)GeometryRenderer).Background = inputPayload.LiveBrush;
        ((GeometryRenderComponent)GeometryRenderer).GradientBox = inputPayload.DestinationRect;
        // Asked before the payload is replaced: after it, the pen compared is the new one with itself.
        var penChanged = !Equals(Payload.Pen, inputPayload.Pen);
        DrawCommand = drawCommand;
        Payload = inputPayload;
        GeometryRenderer.RenderData = drawCommand.RenderData;

        if (rebuild || penChanged)
        {
            geometry.ProcessGeometry(GeometryType.Both);
            ProcessStrokeData(inputPayload.Pen, geometry);
        }
    }
}
