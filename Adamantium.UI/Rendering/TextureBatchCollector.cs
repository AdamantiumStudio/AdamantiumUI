using System.Collections.Generic;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.FX;
using Adamantium.UI.Rendering.Payloads;

namespace Adamantium.UI.Rendering;

// Textured rounded-rect fills (ImageBrush, NineSliceBrush) in one instanced draw; one texture is bound per segment, so a
// texture change splits the batch.
internal sealed class TextureBatchCollector : BrushSdfCollector<TextureItem>
{
    public static bool Enabled = true;

    private ITexture _texture;                          // the pending segment's texture (one bind per draw)
    private SamplerState _sampler;                      // and how its picture is read - one picture's, as the texture is
    // Parallel to the base segment list, for the clean-frame replay.
    private readonly List<(ITexture Texture, SamplerState Sampler)> _segState = new();

    public TextureBatchCollector() : base(256) { }

    protected override IEffectPass DrawPass => IsArray(_texture) ? Effect.TextureSdfArrayPass : Effect.TextureSdfPass;

    protected override EffectParameter GetInstances(BrushEffect effect) => effect.TextureRects;

    protected override void OnBeginFrame(IGraphicsDevice device)
    {
        base.OnBeginFrame(device);
        _segState.Clear();
    }

    protected override void OnSegmentRecorded(int index)
    {
        while (_segState.Count <= index) _segState.Add(default);
        _segState[index] = (_texture, _sampler);
    }

    protected override void OnSegmentInserted(int index)
    {
        while (_segState.Count < index) _segState.Add(default);
        _segState.Insert(index, index > 0 ? _segState[index - 1] : default);
    }

    protected override void BindSegment(int index) => (_texture, _sampler) = _segState[index];

    /// <summary>Still the pending segment's texture? One draw binds one texture, so a change flushes the batch - the
    /// caller asks this before adding (mirrors TextBatchCollector.SameAtlas).</summary>
    public bool SameTexture(ITexture texture) => !Active || _texture == null || _texture == texture;

    protected override void DrawSegment(IGraphicsDevice device, Buffer<TextureItem> buffer, uint count, uint firstInstance, Matrix4x4F projection)
    {
        // NO texture, NO draw. The heap path passes a texture as an INDEX into the device-wide descriptor heap, written
        // into push data by whoever bound it last; drawing this pass without binding one leaves a stale index in place and
        // the shader samples whatever descriptor sits there - in practice the glyph atlas, smeared across the frame. A
        // segment with nothing to sample has nothing to draw either.
        if (_texture is null or GraphicsResource { IsRetired: true })
        {
            return;
        }

        if (!EnsureEffectForDraw(device)) 
            return;
        
        // The kind of texture it is goes in its own parameter; the other is left empty on purpose.
        if (IsArray(_texture))
        {
            Effect.SourceTextureArray.SetResource(_texture);
            Effect.SourceTexture.SetResource(GraphicsResource.UnboundResource);
        }
        else
        {
            Effect.SourceTexture.SetResource(_texture);
            Effect.SourceTextureArray.SetResource(GraphicsResource.UnboundResource);
        }

        Effect.SourceSampler.SetResource(_sampler ?? SamplerStates.LinearClampToEdge);
        base.DrawSegment(device, buffer, count, firstInstance, projection);
    }

    private static bool IsArray(ITexture texture) =>
        texture?.Description is { Dimension: Adamantium.Imaging.TextureDimension.Texture2D, ArrayLayers: > 1 };

    /// <summary>Whether <paramref name="brush"/> fills from a layer of a <see cref="TextureArrayImage"/> - a fill only
    /// this batch draws, which has no per-unit form to fall back to when the batch is out of room.</summary>
    internal static bool IsLayerFill(Brush brush) => brush is TileBrush { ContentSource: ImageLayer };

    /// <summary>The GPU texture a brush samples, or null - either it is not a textured brush, or its source is still
    /// decoding (in which case the next re-render picks it up, the way ImageRenderUnit does). ONE statement of "which
    /// brushes carry a texture", asked by every render unit that can route here rather than restated per shape. A layer
    /// of a <see cref="TextureArrayImage"/> only for <paramref name="layers"/> - the draws that sample an array: the
    /// textured batch and the stroke; everywhere else it has no texture and draws nothing. Nor does a layer the array no
    /// longer holds - given back, or of an earlier generation.</summary>
    internal static ITexture BrushTexture(Brush brush, IResourceFactory factory, Size<double> size = default,
        IUIComponent owner = null, bool layers = false)
    {
        if (brush is TileBrush { ContentSource: ImageLayer layer })
        {
            if (!layers) return null;
            var array = layer.Image.GetOrCreateTexture(factory);
            return layer.Image.Holds(layer) ? array : null;
        }

        var source = brush switch
        {
            TileBrush tile => tile.ContentSource,
            NineSliceBrush nine => nine.Source,
            // Only mica names a picture of its own; acrylic and glass always read what is beneath them.
            MaterialBrush material => MaterialRectCollector.IsWallpaper(material.Material) ? material.Source : null,
            _ => null
        };

        // A LIVE source has to be DRAWN before it can be sampled. Asked every frame and cheap: a picture that is still
        // current does nothing (see VisualBrushRaster).
        if (brush is VisualBrush live)
        {
            VisualBrushRaster.Ensure(live, owner);
            source = live.ContentSource;
        }

        // A picture of Y'CbCr in planes is read only through the sampler of its conversion, which a brush's draws do not
        // have: they draw nothing with it.
        if (source is BitmapSource bitmap)
        {
            var texture = bitmap.GetOrCreateTexture(factory);
            return texture?.YCbCrConversion == null ? texture : null;
        }

        // A VECTOR source has no pixels to sample, so this is where the raster fallback earns its keep: hand over the
        // bake if there is one, and otherwise queue it and draw nothing this frame - the same "not ready yet" answer a
        // picture still being decoded gives. Baked at the rect it is DRAWN in, not at the fill box, so it carries the
        // aspect Stretch asked for (see TileBrushLayout.BakeSize). A nine-slice always fills its box.
        if (source is DrawingImage vector)
        {
            // Baked to the VIEWBOX's slice at the slice's own resolution - see TileBrushLayout.BakeSize. The layout is told
            // the same thing (Layout's sourceIsSlice), so what it names in uv is a fraction of the slice, not of the
            // whole drawing. A FRAME asks a different question and answers it itself (NineSlice.BakeSize): its pieces
            // are not drawn at the shape's scale, so the shape's size is the wrong thing to bake at.
            var tileBrush = brush as TileBrush;
            var bakeSize = brush switch
            {
                TileBrush tiled => TileBrushLayout.BakeSize(tiled, size),
                NineSliceBrush frame => NineSlice.BakeSize(frame, size),
                _ => size
            };
            var slice = tileBrush != null ? TileBrushLayout.SliceOf(tileBrush) : default;
            // Get answers with the exact bake, or a stand-in, or nothing - and queues the exact one itself either way,
            // so a stand-in cannot swallow the order for the bake it is standing in for.
            var baked = DrawingImageRaster.Get(vector, bakeSize, owner, slice);
            if (baked != null)
            {
                return baked.GetOrCreateTexture(factory);
            }
        }

        return null;
    }

    /// <summary>Is the texture behind this brush a BAKE OF THE VIEWBOX'S SLICE rather than of the whole source? True
    /// for a vector source, which is rasterized to exactly what a tile shows (see BrushTexture); false for pixels,
    /// which exist once at their own resolution. The layout has to be told, because it decides what uv means.</summary>
    internal static bool SourceIsSlice(TileBrush brush) => brush?.ContentSource is DrawingImage;

    /// <summary>Whether this fill belongs to the textured batch at all. STATIC because it is asked before the collector
    /// exists: one is built on the first textured fill a cache meets, and most caches never meet one.</summary>
    public static bool WantsBatch(RectanglePayload p) =>
        Enabled && (p.Brush is TileBrush || p.Brush is NineSliceBrush && !p.IsBorderAlone) && DrawsNoOutline(p.Pen);

    // The batch samples the fill and nothing else: a shape with an outline draws itself, outline and all.
    private static bool DrawsNoOutline(Pen pen) => pen == null || pen.Brush == null || pen.Thickness <= 0;

    public bool CanBatch(RectanglePayload p) => WantsBatch(p);

    /// <summary>Bake one textured fill into the pending segment. An <see cref="ImageBrush"/> is one instance; a
    /// <see cref="NineSliceBrush"/> is NINE - the corners at their own size, the edges and center stretched or tiled -
    /// which is the whole trick: one batch, one texture, nine records.</summary>
    public bool TryAdd(RectanglePayload p, Matrix4x4F world, double opacity, Rectangle<int> scissor, Rect logicalBounds,
        ITexture texture, int transformSlot = 0, int fadeSlot = -1, int clipSlot = -1)
    {
        var slices = NineSlice.Count(p.Brush);
        EnsureCpuCapacity(Count + slices);
        if (!Admit(slices))
        {
            return false;
        }
        if (!BakeRun(p, world, opacity, transformSlot, fadeSlot, clipSlot, out var baked, texture))
        {
            return false;
        }

        _texture = texture;
        _sampler = ImageSamplers.Of(p.Brush);
        LastFirst = Count;
        LastCount = baked.Length;
        foreach (var item in baked)
        {
            Items[Count++] = item;
        }
        MarkPending(scissor, logicalBounds);
        return true;
    }

    /// <summary>Bake a textured fill into its records without appending them - what the MOVE path needs to rewrite the
    /// records a unit already occupies: one for a picture, nine for a nine-slice. The caller checks
    /// <see cref="RecordCount"/> first, as a run whose length changed cannot be rewritten in place.</summary>
    public static bool BakeRun(RectanglePayload p, Matrix4x4F world, double opacity, int transformSlot, int fadeSlot,
        int clipSlot, out TextureItem[] items, ITexture texture = null)
    {
        // The nine pieces fill what a border leaves; a picture is laid over the whole shape, the border cut from it.
        var isNineSlice = p.Brush is NineSliceBrush;
        if (!Bake(p.Brush, isNineSlice ? p.FrameInnerRect : p.DestinationRect, p.CornerRadius, BrushShape.Rect, world,
                opacity, transformSlot, fadeSlot, clipSlot, out items, texture))
        {
            return false;
        }

        if (isNineSlice) return true;

        var none = Vector4F.Zero;
        items[0].Inset = RectBatchCollector.BakeBorder(p, opacity, world.M11, world.M22, ref none);
        items[0].Clip.W = p.IsOutlineAlone ? 1 : 0;
        return true;
    }

    /// <summary>How many records this brush bakes: ONE for a picture, NINE for a nine-slice. The move path asks before
    /// patching - a run whose length changed is not something a rewrite in place can express, and that one takes the
    /// walk.</summary>
    public static int RecordCount(Brush brush) => NineSlice.Count(brush);

    /// <summary>Bake ONE textured ellipse into a record without appending it; false for a brush that bakes more than
    /// one record (a nine-slice), which cannot be rewritten through a single slot.</summary>
    public static bool BakeSingleEllipse(EllipsePayload p, Matrix4x4F world, double opacity, int transformSlot, int fadeSlot,
        int clipSlot, out TextureItem item)
        => BakeOne(p.Brush, p.DestinationRect, ProceduralGeometry.CornerRadius.Empty,
            BrushShape.Ellipse(p, (float)world.M11), world, opacity, transformSlot, fadeSlot, clipSlot, out item);

    /// <summary>Bake ONE textured regular polygon into a record without appending it; false for a brush that bakes more
    /// than one record (a nine-slice), which cannot be rewritten through a single slot.</summary>
    public static bool BakeSinglePolygon(RegularPolygonPayload p, Matrix4x4F world, double opacity, int transformSlot, int fadeSlot,
        int clipSlot, out TextureItem item)
        => BakeOne(p.Brush, p.DestinationRect, ProceduralGeometry.CornerRadius.Empty, BrushShape.Polygon(p, (float)world.M11), world, opacity, transformSlot, fadeSlot, clipSlot, out item);

    private static bool BakeOne(Brush brush, Rect destination, ProceduralGeometry.CornerRadius corners, BrushShape shape,
        Matrix4x4F world, double opacity, int transformSlot, int fadeSlot, int clipSlot, out TextureItem item)
    {
        item = default;
        if (!Bake(brush, destination, corners, shape, world, opacity, transformSlot, fadeSlot, clipSlot, out var baked)
            || baked.Length != 1)
        {
            return false;
        }
        item = baked[0];
        return true;
    }

    /// <summary>Where the LAST accepted fill landed and how many records it took - one for a plain picture, nine for a
    /// nine-slice. The move path needs both: patching a unit in place means rewriting ITS run, and a run of nine cannot
    /// be addressed by one slot number.</summary>
    public int LastFirst { get; private set; }

    /// <inheritdoc cref="LastFirst"/>
    public int LastCount { get; private set; }

    /// <summary>Ellipse variant: an ellipse with a textured fill batches into the SAME textured pass, the shape told
    /// apart by a NEGATIVE baked corner radius (TexRectPS branches SdEllipse for it) - the trick PatternRectCollector
    /// uses, so no second pass and no second batch lifecycle. A <see cref="NineSliceBrush"/> does NOT come here: nine
    /// quads cut on four straight lines have no meaning on a curve, which is why CSS border-image is rect-only too.</summary>
    public static bool WantsBatchEllipse(EllipsePayload p)
    {
        if (!Enabled) return false;
        if (p.Brush is not TileBrush) return false;
        if (!DrawsNoOutline(p.Pen)) return false;
        return EllipseBatchCollector.IsCutBatchable(p);
    }

    public bool CanBatchEllipse(EllipsePayload p) => WantsBatchEllipse(p);

    public bool TryAddEllipse(EllipsePayload p, Matrix4x4F world, double opacity, Rectangle<int> scissor, Rect logicalBounds,
        ITexture texture, int transformSlot = 0, int fadeSlot = -1, int clipSlot = -1)
    {
        EnsureCpuCapacity(Count + 1);
        if (!Admit(1))
        {
            return false;
        }
        if (!BakeSingleEllipse(p, world, opacity, transformSlot, fadeSlot, clipSlot, out var item))
        {
            return false;
        }

        _texture = texture;
        _sampler = ImageSamplers.Of(p.Brush);
        // Where THIS fill landed. Set on every accepting path, not just the rect one: the move path reads it to learn
        // which record belongs to this unit, and a stale value from the previous fill points it at somebody else's -
        // dragging a textured polygon by one pixel then rewrote the textured RECTANGLE's record and the rectangle vanished.
        LastFirst = Count;
        LastCount = 1;
        Items[Count++] = item;
        MarkPending(scissor, logicalBounds);
        return true;
    }

    // POLYGON variant: a regular polygon with a textured fill (a picture, a drawing, a live element) batches into the
    // SAME pass. The shape stays a field - one instanced draw, crisp at any zoom - and only the source of the color
    // differs. A NineSliceBrush does not come here for the same reason it does not come to the ellipse: nine quads cut on
    // four straight lines mean nothing on a shape that is not a rect.
    /// <summary>THE one statement for the polygon form - the render unit asks THIS, never its own copy.</summary>
    public static bool WantsBatchPolygon(RegularPolygonPayload p)
    {
        if (!Enabled) return false;
        if (p.Brush is not TileBrush || p.Brush is NineSliceBrush) return false;
        return DrawsNoOutline(p.Pen);
    }

    public bool CanBatchPolygon(RegularPolygonPayload p) => WantsBatchPolygon(p);

    public bool TryAddPolygon(RegularPolygonPayload p, Matrix4x4F world, double opacity, Rectangle<int> scissor, Rect logicalBounds,
        ITexture texture, int transformSlot = 0, int fadeSlot = -1, int clipSlot = -1)
    {
        EnsureCpuCapacity(Count + 1);
        if (!Admit(1))
        {
            return false;
        }
        if (!Bake(p.Brush, p.DestinationRect, ProceduralGeometry.CornerRadius.Empty, BrushShape.Polygon(p, (float)world.M11),
                world, opacity, transformSlot, fadeSlot, clipSlot, out var baked))
        {
            return false;
        }

        _texture = texture;
        _sampler = ImageSamplers.Of(p.Brush);
        // Where THIS fill landed. Set on every accepting path, not just the rect one: the move path reads it to learn
        // which record belongs to this unit, and a stale value from the previous fill points it at somebody else's -
        // dragging a textured polygon by one pixel then rewrote the textured RECTANGLE's record and the rectangle vanished.
        LastFirst = Count;
        LastCount = 1;
        Items[Count++] = baked[0];
        MarkPending(scissor, logicalBounds);
        return true;
    }

    // Bake a textured fill into 1 or 9 instance records. Position -> world; false on a rotated/sheared world (the
    // axis-aligned instance cannot hold it) so the caller falls back to the per-unit path. The four corner radii ride in
    // Radii, scaled with the world; Params.x carries the LARGEST of them, or -1 as the ELLIPSE shape flag.
    private static bool Bake(Brush brush, Rect destinationRect, ProceduralGeometry.CornerRadius corners, BrushShape shape, Matrix4x4F world, double opacity,
        int transformSlot, int fadeSlot, int clipSlot, out TextureItem[] items, ITexture texture = null)
    {
        items = null;
        const float eps = 1e-4f;
        if (System.Math.Abs(world.M12) > eps || System.Math.Abs(world.M21) > eps)
        {
            return false;   // rotation/shear -> per-unit
        }

        var sx = world.M11;
        var sy = world.M22;
        var tx = world.M41;
        var ty = world.M42;
        var r = destinationRect;
        var bounds = new Rect(r.X * sx + tx, r.Y * sy + ty, r.Width * sx, r.Height * sy);
        var rectRadii = RectBatchCollector.BakeRadii(corners, r, sx);
        var radii = shape.RadiiFor(rectRadii);
        var radius = shape.RadiusFlag(rectRadii);

        items = brush switch
        {
            NineSliceBrush nine => NineSlice.Bake(nine, bounds, opacity, transformSlot, fadeSlot, sx, sy,
                texture == null ? default : new Size<double>(texture.Width, texture.Height)),
            TileBrush tile => [Single(tile, bounds, radius, radii, opacity, transformSlot, fadeSlot, sx, sy)],
            _ => null
        };
        if (items == null) return false;

        // Clip and fade slots are stamped on every record here, once for all producers; -1 = none.
        var layer = brush is TileBrush { ContentSource: ImageLayer arrayLayer } ? arrayLayer.Index : 0;
        for (var i = 0; i < items.Length; i++) items[i].Clip = new Vector4F(clipSlot, fadeSlot, layer, 0);
        return true;
    }

    // One record for the plain textured fill. WHERE it is drawn and WHAT it samples come from the brush's tiling and
    // stretch (see TileBrushLayout) - stretched across the shape, fitted inside it, or repeated.
    private static TextureItem Single(TileBrush brush, Rect bounds, float radius, Vector4F radii, double opacity, int transformSlot, int fadeSlot,
        double scaleX, double scaleY)
    {
        var tint = RectBatchCollector.WithOpacity(brush.Tint, opacity * brush.Opacity);

        var layout = TileBrushLayout.Layout(brush, bounds, scaleX, scaleY, SourceIsSlice(brush));

        // The SHAPE stays the shape; only the content inside each tile is fitted. Handing the fitted rect over as the
        // bounds shrank the SDF itself, so a Uniform fill turned a circle into an oval.
        return new TextureItem
        {
            Bounds = new Vector4F((float)bounds.X, (float)bounds.Y, (float)bounds.Width, (float)bounds.Height),
            Params = new Vector4F(radius, transformSlot, layout.Repeats ? 1f : 0f, layout.Mirror),
            Radii = radii,
            Tile = layout.Tile,
            Rotation = layout.Rotation,
            Drawn = layout.Drawn,
            UvRect = layout.UvRect,
            Tint = tint,
            Adjust = brush.ColorAdjustment
        };
    }
}
