using System;
using System.Collections.Generic;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Extensions;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Core.Vertices;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.FX;
using Adamantium.UI.Rendering.Retained;
using Adamantium.Vulkan.Core;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.UI.Rendering.RenderUnits;

public abstract class UIRenderComponent : DeferredDisposableObject
{
    // UI body geometry lives in mappable (BAR) memory and is reused across frames through the buffer manager: a
    // size/shape change rewrites the current frame's ring slot in place (UpdateGeometry) instead of allocating a fresh
    // Vulkan buffer.
    private const MemoryPropertyFlags UiMemory = MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.DeviceLocal;
    private static readonly int VertexStride = System.Runtime.InteropServices.Marshal.SizeOf<UIVertex>();
    private static readonly int TexturedVertexStride = System.Runtime.InteropServices.Marshal.SizeOf<UITexturedVertex>();

    protected GpuBufferManager BufferManager { get; }
    private ReusableBuffer _vertexBuffer;
    private ReusableBuffer _indexBuffer;
    private UIVertex[] _vertices;
    private UITexturedVertex[] _texturedVertices;
    private int[] _indices;
    private uint _vertexCount;
    private uint _indexCount;

    protected UIRenderComponent(IGraphicsDevice device, UIBasicEffect uiBasicEffect, Mesh mesh, GpuBufferManager bufferManager) : base(device)
    {
        GraphicsDevice = device;
        UIBasicEffect = uiBasicEffect;
        BufferManager = bufferManager;
        ColorBlendEquation = ColorBlendEquations.AlphaBlend;
        VertexType = typeof(UIVertex);
        if (mesh != null) SetMesh(mesh);
    }

    /// <summary>The mesh drawn; null when drawn from a snapshot taken of it, which keeps all that is drawn - the mesh
    /// is not held twice, and one let go of by its geometry is not held at all.</summary>
    public Mesh Mesh { get; private set; }

    /// <summary>The box round what is drawn, in its own units: what a picture is laid across.</summary>
    protected Rect Box { get; private set; }

    public Type VertexType { get; set; }

    public PrimitiveType PrimitiveType { get; set; }

    public RenderData RenderData { get; set; }

    public UIBasicEffect UIBasicEffect { get; set; }

    protected IGraphicsDevice GraphicsDevice { get; private set; }

    public ColorBlendEquationEXT ColorBlendEquation { get; set; }

    /// <summary>How its draws test depth; set by the unit that owns it.</summary>
    internal UIDepthTest DepthTest { get; set; }

    // Re-point this component at new geometry of the same kind WITHOUT recreating it (or its buffers): the manager
    // rewrites the existing ring slot in place, growing only if the new geometry needs more room. This is the resize/
    // animation fast path - the unit calls it instead of building a fresh component (and a fresh allocation) per frame.
    public void UpdateGeometry(Mesh mesh) => SetMesh(mesh);

    /// <summary>Re-points at a mesh whose snapshot is already taken: the snapshot's arrays are used as they are, so the
    /// unit holds the mesh once rather than twice. A null snapshot takes one here, as <see cref="UpdateGeometry(Mesh)"/>.</summary>
    internal void UpdateGeometry(Mesh mesh, FrozenMesh snapshot)
    {
        if (snapshot == null)
        {
            SetMesh(mesh);
            return;
        }

        // The box of the points drawn - the mesh's, while it has them; a mesh let go of by its geometry, the fill's.
        _texturedVertices = null;
        SetSnapshot(null, snapshot.Topology, mesh is { HasPoints: true } ? BoxOf(mesh) : snapshot.Bounds,
            snapshot.Vertices, snapshot.Indices is { Length: > 0 } indices ? indices : null);
    }

    /// <summary>Whether the vertices carry where the texture is sampled (<see cref="UITexturedVertex"/>) - a picture's -
    /// rather than the point alone. Asked from the constructor, so it must not read the subclass's own state.</summary>
    protected virtual bool SamplesTextureCoordinates => false;

    private void SetMesh(Mesh mesh)
    {
        // Already fresh arrays - we own them.
        var textured = SamplesTextureCoordinates ? mesh?.ToUITexturedVertices() : null;
        var vertices = textured == null ? mesh?.ToUIVertices() : null;
        var count = textured?.Length ?? vertices?.Length ?? 0;
        // COPY the indices. Taking mesh.Indices by reference aliased the live mesh's own array, so a later
        // re-tessellation (which rewrites the mesh IN PLACE) silently changed the index data of an already-built unit -
        // this component must hold a snapshot, exactly as it does for the vertices.
        var indices = mesh is { HasIndices: true } && count > 0 ? (int[])mesh.Indices.Clone() : null;
        _texturedVertices = textured;
        SetSnapshot(mesh, mesh?.MeshTopology ?? PrimitiveType, BoxOf(mesh), vertices, indices);
    }

    private static Rect BoxOf(Mesh mesh)
    {
        if (mesh == null)
        {
            return Rect.Empty;
        }

        var bounds = mesh.Bounds;
        return new Rect(bounds.Center.X - bounds.HalfExtent.X, bounds.Center.Y - bounds.HalfExtent.Y, bounds.Size.X,
            bounds.Size.Y);
    }

    private void SetSnapshot(Mesh mesh, PrimitiveType topology, Rect box, UIVertex[] vertices, int[] indices)
    {
        Mesh = mesh;
        PrimitiveType = topology;
        Box = box;

        _vertices = vertices;
        if (vertices != null) _texturedVertices = null;
        var count = _texturedVertices?.Length ?? _vertices?.Length ?? 0;
        _vertexCount = (uint)count;
        _indices = _vertexCount > 0 ? indices : null;
        _indexCount = _indices != null ? (uint)_indices.Length : 0u;

        // Buffers are allocated lazily on the first individual Render, since batched units never draw themselves.
        _vertexBuffer?.Invalidate();
        _indexBuffer?.Invalidate();
    }

    /// <summary>The element this draw belongs to. Needed where a fill has to be PRODUCED rather than read: a vector
    /// source is baked at the size this unit draws it, and the bake needs the owner's data and a way to notify it.</summary>
    public IUIComponent Owner { get; set; }

    public void Update(Matrix4x4F transform, Matrix4x4F projectionMatrix)
    {
        RenderData.TransformMatrix = transform;
        RenderData.ProjectionMatrix = projectionMatrix;
    }

    /// <summary>Out-of-render-pass work, recorded before BeginRendering. Base is a no-op.</summary>
    public virtual void PreRender() { }

    /// <summary>The device pixels a box in this component's own units covers, clamped to the viewport: what it may use
    /// of the shared depth as scratch. False when it covers none, or a corner lies behind the eye.</summary>
    protected bool TryDeviceBounds(float minX, float minY, float maxX, float maxY, out Rect2D bounds)
    {
        bounds = default;
        var viewports = GraphicsDevice.CurrentViewports;
        if (viewports is not { Length: > 0 })
        {
            return false;
        }

        var toClip = RenderData.TransformMatrix * RenderData.ProjectionMatrix;
        float clipMinX = float.MaxValue, clipMinY = float.MaxValue, clipMaxX = float.MinValue, clipMaxY = float.MinValue;
        for (var corner = 0; corner < 4; corner++)
        {
            var cornerX = (corner & 1) == 0 ? minX : maxX;
            var cornerY = (corner & 2) == 0 ? minY : maxY;
            var depth = cornerX * toClip.M14 + cornerY * toClip.M24 + toClip.M44;
            if (!(depth > 1e-6f))
            {
                return false;
            }

            var clipX = (cornerX * toClip.M11 + cornerY * toClip.M21 + toClip.M41) / depth;
            var clipY = (cornerX * toClip.M12 + cornerY * toClip.M22 + toClip.M42) / depth;
            if (!float.IsFinite(clipX) || !float.IsFinite(clipY))
            {
                return false;
            }

            clipMinX = Math.Min(clipMinX, clipX);
            clipMaxX = Math.Max(clipMaxX, clipX);
            clipMinY = Math.Min(clipMinY, clipY);
            clipMaxY = Math.Max(clipMaxY, clipY);
        }

        var viewport = viewports[0];
        var left = (int)Math.Floor((clipMinX * 0.5f + 0.5f) * viewport.Width + viewport.X);
        var top = (int)Math.Floor((clipMinY * 0.5f + 0.5f) * viewport.Height + viewport.Y);
        var right = (int)Math.Ceiling((clipMaxX * 0.5f + 0.5f) * viewport.Width + viewport.X);
        var bottom = (int)Math.Ceiling((clipMaxY * 0.5f + 0.5f) * viewport.Height + viewport.Y);
        left = Math.Clamp(left, (int)viewport.X, (int)(viewport.X + viewport.Width));
        top = Math.Clamp(top, (int)viewport.Y, (int)(viewport.Y + viewport.Height));
        right = Math.Clamp(right, left, (int)(viewport.X + viewport.Width));
        bottom = Math.Clamp(bottom, top, (int)(viewport.Y + viewport.Height));
        if (right == left || bottom == top)
        {
            return false;
        }

        bounds = new Rect2D
        {
            Offset = new Offset2D { X = left, Y = top },
            Extent = new Extent2D { Width = (uint)(right - left), Height = (uint)(bottom - top) }
        };
        return true;
    }

    /// <summary>A frame of what it shows was submitted elsewhere and has not been taken in yet.</summary>
    public virtual bool AwaitsFrame => false;

    public virtual void Render()
    {
        if (_vertexCount == 0) return;

        // First INDIVIDUAL draw: lazily create the per-unit buffer (batched units never get here, so never allocate).
        // Rent this frame's ring slot; upload the geometry only if the slot is stale (a static body settles to zero
        // work after the first N frames, an animated one writes only the current slot - never a new allocation).
        _vertexBuffer ??= ToDispose(BufferManager.CreateBuffer(BufferUsageFlags.VertexBuffer, UiMemory, "mesh vertices"));
        var stride = _texturedVertices != null ? TexturedVertexStride : VertexStride;
        var vertexBuffer = _vertexBuffer.Acquire((ulong)(_vertexCount * (uint)stride), out var writeVertices);
        if (writeVertices)
        {
            if (_texturedVertices != null) vertexBuffer.SetData(_texturedVertices, 0, _vertexCount);
            else vertexBuffer.SetData(_vertices, 0, _vertexCount);
        }

        GraphicsDevice.VertexType = _texturedVertices != null ? typeof(UITexturedVertex) : VertexType;
        GraphicsDevice.PolygonMode = PolygonMode.Fill;
        GraphicsDevice.PrimitiveTopology = PrimitiveType;
        GraphicsDevice.ColorBlendEquation = ColorBlendEquation;
        DepthTesting.Apply(GraphicsDevice, DepthTest);

        if (_indexCount > 0)
        {
            _indexBuffer ??= ToDispose(BufferManager.CreateBuffer(BufferUsageFlags.IndexBuffer, UiMemory, "mesh indices"));
            var indexBuffer = _indexBuffer.Acquire((ulong)(_indexCount * sizeof(int)), out var writeIndices);
            if (writeIndices) indexBuffer.SetData(_indices, 0, _indexCount);
            // DrawIndexed binds both the vertex and index buffers itself - don't bind them again. The over-allocated
            // ring buffer may be larger than the geometry, so draw the actual index count, not the buffer's capacity.
            GraphicsDevice.DrawIndexed(vertexBuffer, indexBuffer, indexCount: _indexCount);
        }
        else
        {
            GraphicsDevice.SetVertexBuffer(vertexBuffer);
            GraphicsDevice.Draw(_vertexCount, 1);
        }
    }
}

public class GeometryRenderComponent : UIRenderComponent
{
    private readonly IResourceFactory _resourceFactory;

    public GeometryRenderComponent(IGraphicsDevice graphicsDevice, UIBasicEffect uiBasicEffect, Mesh mesh, Brush background, GpuBufferManager bufferManager, IResourceFactory resourceFactory = null) : base(graphicsDevice, uiBasicEffect, mesh, bufferManager)
    {
        Background = background;
        _resourceFactory = resourceFactory;
    }

    /// <summary>A body drawing from a snapshot already taken of its mesh (see <see cref="UIRenderComponent.UpdateGeometry(Mesh, FrozenMesh)"/>).</summary>
    internal GeometryRenderComponent(IGraphicsDevice graphicsDevice, UIBasicEffect uiBasicEffect, Mesh mesh, FrozenMesh snapshot, Brush background, GpuBufferManager bufferManager, IResourceFactory resourceFactory) : base(graphicsDevice, uiBasicEffect, null, bufferManager)
    {
        UpdateGeometry(mesh, snapshot);
        Background = background;
        _resourceFactory = resourceFactory;
    }

    public Brush Background { get; set; }

    public override void Render()
    {
        // The brush's CURRENT appearance, not the one it had when this was recorded: Background holds the live brush and
        // republishes its snapshot on every change, so dragging a brush parameter shows up without a re-record. A brush
        // that is already frozen is its own snapshot, so this is a no-op for the paths that hand one over.
        var brush = Background?.Snapshot ?? Background;

        // A picture on ARBITRARY geometry. The rounded rect and the ellipse sample their texture in the SDF batches; a
        // tessellated shape has no SDF, so it is drawn here - one draw per shape, not instanced (which is where the
        // gradient and pattern fills started too).
        if (brush is TileBrush image)
        {
            RenderTextured(image);
            return;
        }

        // A gradient the batches turned away - one they have no room to record.
        if (brush is GradientBrush gradient)
        {
            RenderGradient(gradient);
            return;
        }

        // A brush this path cannot paint is DRAWN NOT AT ALL. It used to fall through to base.Render() with no pass
        // applied, so the geometry was drawn with whatever effect state the PREVIOUS draw left bound - in practice the
        // glyph pass, which smeared the font atlas across the frame and cost hours to trace. Nothing on screen is the
        // honest answer; the batches paint every brush that has a batch, and one that does not belongs to neither path.
        if (brush is not SolidColorBrush solidColor)
        {
            UnpaintableBrush.ReportOnce(Background);
            return;
        }

        var world = RenderData.TransformMatrix;
        UIBasicEffect.Wvp.SetValue(world * RenderData.ProjectionMatrix);
        UIBasicEffect.Opacity.SetValue(RenderData.Opacity);

        var fill = solidColor.Color.ToVector4();
        fill.W *= (float)solidColor.Opacity;   // fold the brush's own Opacity into the color alpha
        UIBasicEffect.FillColor.SetValue(fill);
        // Fully transparent fill -> force zero opacity. Value check (not `== Brushes.Transparent`) so a FROZEN clone of
        // Transparent - a different instance from the shared static - is still recognized (payload brushes are frozen).
        if (solidColor.Color.A == 0)
        {
            UIBasicEffect.Opacity.SetValue(0f);
        }
        UIBasicEffect.BasicSolidColorPass.Apply();

        base.Render();
    }

    private GradientUniforms _gradient;

    /// <summary>The box a gradient fill spans, in the shape's local units, when it is not the mesh's own: a rect, ellipse
    /// or polygon spans its whole destination, as its batch spans it, so the gradient does not jump between the two.
    /// </summary>
    public Rect? GradientBox { get; set; }

    // The gradient across the shape's box, packed as the batches pack it.
    private void RenderGradient(GradientBrush gradient)
    {
        var box = GradientBox ?? Box;
        if (box.Width <= 0 || box.Height <= 0)
        {
            return;
        }

        var bounds = new Vector4F((float)box.X, (float)box.Y, (float)box.Width, (float)box.Height);
        UIBasicEffect.Wvp.SetValue(RenderData.TransformMatrix * RenderData.ProjectionMatrix);
        UIBasicEffect.Opacity.SetValue(RenderData.Opacity);
        UIBasicEffect.FillBounds.SetValue(bounds);
        (_gradient ??= new GradientUniforms(UIBasicEffect)).Set(gradient, (float)gradient.Opacity, bounds);
        UIBasicEffect.BasicGradientFillPass.Apply();

        base.Render();
    }

    // Map the picture across the shape's own LOCAL box (a tessellated mesh carries no usable uv0) with the SAME tiling
    // arithmetic the textured batch uses, so a brush looks identical whichever shape it is on. A source still decoding
    // has no texture yet: draw nothing this frame and let the re-render pick it up.
    private void RenderTextured(TileBrush image)
    {
        var world = RenderData.TransformMatrix;
        var box = Box;
        if (box.Width <= 0 || box.Height <= 0)
        {
            return;
        }

        // The box first: it is what a vector source must be baked at, since this path maps the picture across it.
        var texture = TextureBatchCollector.BrushTexture(image, _resourceFactory, box.Size, Owner);
        if (texture == null)
        {
            return;
        }

        // The mesh is in LOCAL units and the world scale is applied by the vertex shader, so a tile is sized against the
        // scale here - otherwise the picture would tile by local units and change density with the element's scale.
        var layout = TileBrushLayout.Layout(image, box, world.M11, world.M22, TextureBatchCollector.SourceIsSlice(image));
        var tint = image.Tint.ToVector4();
        tint.W *= (float)image.Opacity;

        UIBasicEffect.Wvp.SetValue(world * RenderData.ProjectionMatrix);
        UIBasicEffect.Opacity.SetValue(RenderData.Opacity);
        UIBasicEffect.FillBounds.SetValue(new Vector4F((float)box.X, (float)box.Y, (float)box.Width, (float)box.Height));
        UIBasicEffect.TexTile.SetValue(layout.Tile);
        UIBasicEffect.TexRotation.SetValue(layout.Rotation);
        UIBasicEffect.TexDrawn.SetValue(layout.Drawn);
        UIBasicEffect.TexUvRect.SetValue(layout.UvRect);
        UIBasicEffect.TexTint.SetValue(tint);
        UIBasicEffect.TexAdjust.SetValue(image.ColorAdjustment);
        UIBasicEffect.TexRepeat.SetValue(layout.Repeats ? 1f : 0f);
        UIBasicEffect.TexMirror.SetValue(layout.Mirror);
        UIBasicEffect.ShaderTexture.SetResource(texture);
        UIBasicEffect.SampleType.SetResource(ImageSamplers.Of(image));
        UIBasicEffect.BasicTexturedFillPass.Apply();

        base.Render();
    }
}

/// <summary>Says ONCE per brush type that the per-unit path was handed something it cannot paint. Once, because this sits
/// in a per-frame draw: a message per frame would be a flood, and the useful information - WHICH brush has no per-unit
/// form - is the same every time.</summary>
internal static class UnpaintableBrush
{
    private static readonly HashSet<Type> Reported = [];

    public static void ReportOnce(Brush brush)
    {
        var type = brush?.GetType();
        if (type == null) return;

        lock (Reported)
        {
            if (!Reported.Add(type)) return;
        }

        Serilog.Log.Logger.Warning(
            "{Brush} has no per-unit draw: a shape filled with it and REJECTED by the batches draws nothing. " +
            "Either give the batch a path for it, or give this brush a per-unit form.", type.Name);
    }
}

public class ImageRenderComponent : UIRenderComponent
{
    public ImageRenderComponent(IGraphicsDevice device, UIBasicEffect uiBasicEffect, Mesh mesh, ITexture texture, GpuBufferManager bufferManager) : base(device, uiBasicEffect, mesh, bufferManager)
    {
        Texture = texture;
    }

    public ImageRenderComponent(IGraphicsDevice device, UIBasicEffect uiBasicEffect, Mesh mesh, Brush background, GpuBufferManager bufferManager) : base(device, uiBasicEffect, mesh, bufferManager)
    {
        Background = background;
    }
    
    public Brush Background { get; set; }

    public ITexture Texture { get; set; }

    protected override bool SamplesTextureCoordinates => true;

    /// <summary>Set when <see cref="Texture"/> is an animation's frame ARRAY: which layer to sample. Advancing the
    /// animation writes this number and nothing else - no upload, no rebuild.</summary>
    public int? FrameLayer { get; set; }

    /// <summary>The palette of a frame array whose layers hold palette indices; null when they hold the colors.</summary>
    public ITexture FramePalette { get; set; }

    /// <summary>The picture drawn, whose <see cref="ImageSource.Sampling"/> the sampler follows - read at every draw, so
    /// a change shows at once.</summary>
    public ImageSource Image { get; set; }

    private SamplerState Sampler => ImageSamplers.Of(Image);

    /// <summary>When set, this image is backed by an externally produced shared surface. Sampled via
    /// <see cref="Texture"/>, refreshed each frame by the latch in <see cref="PreRender"/>.</summary>
    public SharedSurface SharedSource { get; set; }

    public override bool AwaitsFrame => SharedSource?.AwaitsFrame == true;

    // Draws the import's copy of the newest frame, not the surface: the producer writes its next frame into the surface
    // once the copy is done, while this frame and later ones still sample the copy.
    public override void PreRender()
    {
        if (SharedSource == null)
        {
            return;
        }

        SharedSource.LatchCopy(GraphicsDevice);
        Texture = SharedSource.LatchedCopy;
    }

    public override void Render()
    {
        // No frame copied out of the shared surface yet: nothing to draw.
        if (SharedSource != null && Texture == null)
        {
            return;
        }

        var world = RenderData.TransformMatrix;;
        UIBasicEffect.Wvp.SetValue(world * RenderData.ProjectionMatrix);
        UIBasicEffect.Opacity.SetValue(RenderData.Opacity);

        if (Background is SolidColorBrush solidColor)
        {
            var fill = solidColor.Color.ToVector4();
            fill.W *= (float)solidColor.Opacity;   // fold the brush's own Opacity into the color alpha
            UIBasicEffect.FillColor.SetValue(fill);
        }
        
        if (Texture == null)
        {
            if (Background is SolidColorBrush)
            {
                UIBasicEffect.BasicSolidColorPass.Apply();
            }
        }
        else if (Texture.YCbCrConversion != null)
        {
            // Y'CbCr in planes: read as RGB through the sampler of its conversion - linear, whatever the image asks.
            UIBasicEffect.YCbCrTexture.SetResource(Texture);
            UIBasicEffect.BasicTexturedYCbCrPass.Apply();
        }
        else if (FrameLayer is { } paletted && FramePalette != null)
        {
            UIBasicEffect.PaletteIndices.SetResource(Texture);
            UIBasicEffect.Palette.SetResource(FramePalette);
            UIBasicEffect.TextureLayer.SetValue((float)paletted);
            UIBasicEffect.BasicPalettedArrayPass.Apply();
        }
        else if (FrameLayer is { } layer)
        {
            // An animation: the frames are layers of ONE texture and this draw picks one. Nothing is uploaded per frame.
            UIBasicEffect.ShaderTextureArray.SetResource(Texture);
            UIBasicEffect.TextureLayer.SetValue((float)layer);
            UIBasicEffect.SampleType.SetResource(Sampler);
            UIBasicEffect.BasicTexturedArrayPass.Apply();
        }
        else
        {
            UIBasicEffect.ShaderTexture.SetResource(Texture);
            UIBasicEffect.SampleType.SetResource(Sampler);
            UIBasicEffect.BasicTexturedPass.Apply();
        }
        
        base.Render();
    }

    /// <summary>The image whose import <see cref="SharedSource"/> is, held through
    /// <see cref="Core.Media.Imaging.SharedSurfaceImage.HoldImport"/> and released when this component is disposed.</summary>
    public Core.Media.Imaging.SharedSurfaceImage SharedImage { get; set; }

    // Reached via the deferred queue, so no frame still samples the import; bitmap textures belong to their BitmapSource.
    protected override void Dispose(bool disposeManagedResources)
    {
        SharedImage?.ReleaseImport();
        SharedImage = null;
        base.Dispose(disposeManagedResources);
    }
}

public class TextRenderComponent : UIRenderComponent
{
    public TextRenderComponent(IGraphicsDevice device,
        UIBasicEffect uiBasicEffect,
        FontRenderer fontRenderer,
        TextLayout textLayout,
        TextRenderingParameters renderingParameters,
        Brush background,
        Brush foreground,
        Brush stroke,
        GpuBufferManager bufferManager) : base(device, uiBasicEffect, null, bufferManager)
    {
        FontRenderer = fontRenderer;
        TextLayout = textLayout;
        RenderingParameters = renderingParameters;
        Background = background;
        Foreground = foreground;
        Stroke = stroke;
    }

    public FontRenderer FontRenderer { get; }

    public TextLayout TextLayout { get; }
    public TextRenderingParameters RenderingParameters { get; }
    public Brush Background { get; set; }
    public Brush Foreground { get; set; }

    public Brush Stroke { get; set; }

    // The frozen glyph snapshot BOTH text paths bake from (set by TextRenderUnit after each TextLayout.Update): the batch
    // packs it into the shared SSBO, the direct draw uploads it into this component's own vertex buffer
    // (EnsureGlyphVtx). Neither reads the live, reshaped-in-place TextLayout at draw, so the whole text draw path is a pure
    // function of the frozen snapshot - render-thread safe. Null only before the first snapshot.
    private FrozenGlyphRun _glyphRun;
    public FrozenGlyphRun GlyphRun
    {
        get => _glyphRun;
        set { _glyphRun = value; _glyphVtxDirty = true; }
    }

    // Per-block vertex buffer for the direct draw, uploaded from the FROZEN glyph run (never the live layout).
    // Lazily allocated (only if a block ever falls to the direct draw - batched text never touches it), reused + re-uploaded
    // when the run changes, and replaced by a larger one when the run outgrows it.
    private Buffer<FontItem> _glyphVtx;
    private bool _glyphVtxDirty;

    private Buffer<FontItem> EnsureGlyphVtx()
    {
        var run = GlyphRun;
        if (_glyphVtx == null || _glyphVtx.ElementCount < (ulong)run.Count)
        {
            var capacity = 64;
            while (capacity < run.Count)
            {
                capacity *= 2;
            }

            // The new one first: the GPU out of memory, the old one stays and the next frame asks again.
            var made = Adamantium.Graphics.Buffer.Vertex.New<FontItem>(GraphicsDevice, (uint)capacity,
                Adamantium.Graphics.BufferMemoryUsage.UploadFromCpuToGpu);
            if (_glyphVtx != null)
            {
                RemoveToDispose(_glyphVtx);
                GraphicsDevice.AddToDeferDisposeQueue(_glyphVtx);
            }

            _glyphVtx = ToDispose(made);
            _glyphVtxDirty = true;
        }

        if (_glyphVtxDirty)
        {
            _glyphVtx.SetData((ReadOnlySpan<FontItem>)run.Glyphs.AsSpan(0, run.Count));
            _glyphVtxDirty = false;
        }
        return _glyphVtx;
    }

    internal TransformTable EffectTable { get; private set; }
    internal int EffectHead { get; private set; } = -1;
    private int _lastEffectSlot = -1;

    internal void UseEffects(TransformTable table, int head, int lastSlot)
    {
        EffectTable = table;
        EffectHead = head;
        _lastEffectSlot = lastSlot;
    }

    // A slot past this frame's buffer would be read out of the allocation.
    internal (ulong Table, int Head) Effects() =>
        EffectHead >= 0 && EffectTable != null && EffectTable.IsSlotLive(_lastEffectSlot)
            ? (EffectTable.DeviceAddress, EffectHead)
            : (0, -1);

    public void UpdateColors(Brush background, Brush foreground, Brush stroke)
    {
        Background = background;
        Foreground = foreground;
        Stroke = stroke;
    }

    // Draws one block's glyphs straight into the main pass: local + TextArea, then world and projection (row vectors).
    public override void Render()
    {
        if (GlyphRun == null || Foreground is not SolidColorBrush solid) return;
        var textArea = RenderingParameters.TextArea;
        var mvp = Matrix4x4.CreateTranslation<float>(textArea.X, textArea.Y, 5)
                  * RenderData.TransformMatrix
                  * RenderData.ProjectionMatrix;
        var foreground = solid.Color;
        var (table, head) = Effects();
        FontRenderer.DrawLayoutDirect(
            SamplerStates.LinearFont,
            EnsureGlyphVtx(),
            (uint)GlyphRun.Count,
            GlyphRun.Atlas,
            GlyphRun.FontSize,
            foreground,
            mvp,
            RenderData.Opacity,
            RenderData.RoundedClipBox,      // the rounded ancestor clip the batched path gets from the table by slot
            RenderData.RoundedClipRadii,
            table,
            head,
            DepthTesting.CompareOf(DepthTest),
            DepthTesting.Writes(DepthTest));
    }
}