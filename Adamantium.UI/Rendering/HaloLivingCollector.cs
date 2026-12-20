using System;
using System.Collections.Generic;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.FX;

namespace Adamantium.UI.Rendering;

// Living aura bands, whose reach wanders along the outline over time; separate from HaloRectCollector so still bands
// skip the noise shader. Rects and ellipses compute distance, other geometry reads a per-segment field.
internal sealed class HaloLivingCollector : ShapeSdfCollector<HaloLivingItem>
{
    /// <summary>What the cache's instance's flow clocks read for the frame being drawn.</summary>
    internal FlowTimes Times { get; init; }

    public static bool Enabled = true;

    private ITexture _field;
    private readonly List<ITexture> _segState = new();

    public HaloLivingCollector() : base(64) { }

    protected override IEffectPass DrawPass => Effect.BatchHaloLivingPass;

    protected override EffectParameter GetInstances(BatchEffect effect) => effect.LivingHalos;

    protected override void OnBeginFrame(IGraphicsDevice device)
    {
        base.OnBeginFrame(device);
        _segState.Clear();
        _field = null;
    }

    protected override void OnSegmentRecorded(int index)
    {
        while (_segState.Count <= index) _segState.Add(null);
        _segState[index] = _field;
    }

    protected override void OnSegmentInserted(int index)
    {
        while (_segState.Count < index) _segState.Add(null);
        _segState.Insert(index, index > 0 ? _segState[index - 1] : null);
    }

    protected override void BindSegment(int index) => _field = _segState[index];

    // The reach wanders only while it flows: at Flow 0 the shader's phase is 0 whatever the clock says.
    protected override bool Moves(int first, int count)
    {
        foreach (ref readonly var item in Items.AsSpan(first, count))
        {
            if (item.Field.Y > 0f && item.Field.Z != 0f) return true;
        }

        return false;
    }

    public bool SameField(ITexture field) => field == null || _field == null || _field == field;

    protected override void DrawSegment(IGraphicsDevice device, Buffer<HaloLivingItem> buffer, uint count, uint firstInstance, Matrix4x4F projection)
    {
        // The shared flow clock, the same one the animated noise brushes advance on - so a breathing aura and a flowing
        // noise fill drift together rather than each on its own timebase.
        if (!EnsureEffectForDraw(device)) return;
        Effect.Time.SetValue((float)(Times?.Noise ?? 0));

        if (_field != null)
        {
            Effect.SourceTexture.SetResource(_field);
            Effect.SourceSampler.SetResource(SamplerStates.LinearClampToEdge);
        }

        base.DrawSegment(device, buffer, count, firstInstance, projection);
    }

    /// <summary>Whether this command wears a living aura. STATIC because it is asked before the collector exists.</summary>
    public static bool WantsBatch(RenderData data) => Enabled && data?.LivingHalo != null;

    /// <summary>How far past the outline it can reach at its widest - the wander adds to the reach, so the overlap test
    /// has to grow the element's box by more than a still band of the same radius would need.</summary>
    public static double MaxReach(LivingBand? band)
        => band is { Inner: false } b ? b.Reach : 0;

    public bool TryAdd(LivingBand band, Rect destinationRect, ProceduralGeometry.CornerRadius corners, HaloShape shape, Matrix4x4F world,
        double opacity, Rectangle<int> scissor, Rect logicalBounds, Vector4F color, int transformSlot = 0,
        ITexture field = null, double fieldRange = 0, int clipSlot = -1, int fadeSlot = -1, double underWidth = 0)
    {
        const float eps = 1e-4f;
        if (System.Math.Abs(world.M12) > eps || System.Math.Abs(world.M21) > eps)
        {
            return false;   // rotation/shear -> the band would not follow the shape
        }

        EnsureCpuCapacity(Count + 1);
        if (Count + 1 > GpuCapacity) return false;

        if (!BakeItem(band, destinationRect, corners, shape, world, opacity, color, transformSlot, fieldRange, clipSlot, fadeSlot, out var baked, underWidth))
            return false;

        Items[Count++] = baked;
        if (field != null) _field = field;
        MarkPending(scissor, logicalBounds);
        return true;
    }

    /// <summary>Bake one living band WITHOUT appending it. False = not bakeable this way (a rotated/sheared world, or a
    /// band that has faded to nothing).</summary>
    public static bool BakeItem(LivingBand band, Rect destinationRect, ProceduralGeometry.CornerRadius corners,
        HaloShape shape, Matrix4x4F world, double opacity, Vector4F color, int transformSlot, double fieldRange,
        int clipSlot, int fadeSlot, out HaloLivingItem item, double underWidth = 0)
    {
        item = default;
        const float eps = 1e-4f;
        if (System.Math.Abs(world.M12) > eps || System.Math.Abs(world.M21) > eps) return false;

        color.W *= (float)opacity;
        if (color.W <= 0f) return false;

        // The bake goes INTO the instance and the slot on top - see HaloRectCollector.TryAdd for why dropping it put a
        // band in the top-left corner. Slot units, not device px: the vertex stage scales bounds and band together.
        var sx = world.M11; var sy = world.M22; var tx = world.M41; var ty = world.M42;
        var iso = System.Math.Min(sx, sy);
        var radii = RectBatchCollector.BakeRadii(corners, destinationRect, iso);
        item = new HaloLivingItem
        {
            Bounds = new Vector4F((float)(destinationRect.X * sx + tx), (float)(destinationRect.Y * sy + ty),
                (float)(destinationRect.Width * sx), (float)(destinationRect.Height * sy)),
            Params = new Vector4F(RectBatchCollector.MaxOf(radii), transformSlot, (float)shape,
                HaloRectCollector.Side(band.Inner, underWidth)),
            Radii = radii,
            Band = new Vector4F(0, 0, band.Spread * iso, band.Softness * iso),
            Field = new Vector4F((float)fieldRange * iso, band.Turbulence, band.Flow, band.Detail),
            Color = new Color(color),
            // .y = the rounded clip's slot, .z = the opacity slot (-1 = none for either) - Field is full here, so both
            // ride in the ramp's spare components.
            Ramp = new Vector4F(band.StopCount, clipSlot, fadeSlot, (float)(underWidth * iso))
        };

        if (band.Palette is { Length: >= 8 } p && band.Offsets is { Length: >= 8 } o)
        {
            item.Stop0 = new Color(p[0]); item.Stop1 = new Color(p[1]); item.Stop2 = new Color(p[2]); item.Stop3 = new Color(p[3]);
            item.Stop4 = new Color(p[4]); item.Stop5 = new Color(p[5]); item.Stop6 = new Color(p[6]); item.Stop7 = new Color(p[7]);
            item.Offsets0 = new Vector4F(o[0], o[1], o[2], o[3]);
            item.Offsets1 = new Vector4F(o[4], o[5], o[6], o[7]);
        }

        return true;
    }
}
