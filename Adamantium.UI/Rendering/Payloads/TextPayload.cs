using System;
using System.Collections.Generic;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Rendering.Payloads;

public class TextPayload(
    TextRenderingParameters renderingParameters,
    Size<double> desiredSize,
    TextLayout textLayout,
    Brush foreground,
    Brush background,
    Brush stroke,
    Matrix4x4F? localTransform = null,
    IReadOnlyList<GlyphEffect> effects = null,
    RectangleF? window = null) : IEquatable<TextPayload>, IRenderCachePolicy, IPlacedPayload
{
    /// <summary>The part of the layout drawn, in its units: the glyphs touching it; null for all of them.</summary>
    public RectangleF? Window { get; } = window;

    /// <summary>Where the glyphs' ink lies in the layout's units, when the caller knows it - glyphs it placed reach above
    /// the origin and past <see cref="DesiredSize"/>; null to take the size with room for overhangs.</summary>
    public Core.Rect? Ink { get; init; }

    /// <summary>Where this run sits ON TOP of the element's world transform. The text quad is anchored at its own CENTER
    /// in mesh-local space and placed by the unit's transform - the text AREA only aligns the run inside the layout - so
    /// a drawing putting several runs at their own spots inside one element has nowhere else to say where they go.</summary>
    public Matrix4x4F LocalTransform { get; } = localTransform ?? Matrix4x4F.Identity;

    /// <summary>The placement <see cref="LocalTransform"/> moves with, or null - see
    /// <see cref="GeometryPayload.Placement"/>.</summary>
    public Placement Placement { get; private set; }

    public long PlacedVersion { get; private set; }

    void IPlacedPayload.PlaceBy(Placement placement)
    {
        Placement = placement;
        PlacedVersion = placement.Version;
    }

    public TextRenderingParameters TextRenderingParameters { get; } = renderingParameters;
    public Size<double> DesiredSize { get; } = desiredSize;
    public TextLayout TextLayout { get; } = textLayout;
    // A text snapshot: TextBlock reshapes one TextLayout in place, so only this string tells payloads apart.
    public string Text { get; } = textLayout?.Text;

    // ...and this, when the text and size stay the same but the glyphs move: a new last-line alignment, kashidas off.
    public int Revision { get; } = textLayout?.Revision ?? 0;

    /// <summary>The text as it was laid out when recorded: the frame is drawn on another thread, by when the layout may
    /// have been laid out again - a block in a grid is measured at several widths a pass.</summary>
    public LaidText Laid { get; } = textLayout?.Laid ?? default;

    /// <summary>The ranges drawn apart from the rest, as they were when the text was recorded; empty for none.</summary>
    public IReadOnlyList<GlyphEffect> Effects { get; } = effects ?? [];

    /// <summary>The layout: a run of it goes back to the unit holding its glyphs wherever it now stands among the
    /// element's draws - a map's labels come and go every frame.</summary>
    public object Content => TextLayout;

    // The LIVE brushes, read through their immutable snapshots - see RectanglePayload.
    private readonly Brush _foreground = foreground?.ForRendering();
    private readonly Brush _background = background?.ForRendering();
    private readonly Brush _stroke = stroke?.ForRendering();

    public Brush Foreground => _foreground?.Snapshot;
    public Brush Background => _background?.Snapshot;
    public Brush Stroke => _stroke?.Snapshot;

    // The live brushes by reference, for their paint versions - see RectanglePayload.LiveBrush.
    internal Brush LiveForeground => _foreground;
    internal Brush LiveBackground => _background;
    internal Brush LiveStroke => _stroke;

    public override int GetHashCode()
    {
        return HashCode.Combine(TextRenderingParameters, DesiredSize, TextLayout, Revision, Foreground, Background, Stroke,
            HashCode.Combine(Placement != null ? Placement.GetHashCode() : LocalTransform.GetHashCode(), Effects.Count,
                Window));
    }

    public bool RequiresBufferRebuild(IRenderCachePolicy newState)
    {
        if (newState is not TextPayload payload) return true;

        // The glyphs do not carry their effects, which the shaders read from the table; but a long text builds all of
        // them only while it has any.
        return DesiredSize != payload.DesiredSize || Text != payload.Text || TextLayout != payload.TextLayout ||
               Revision != payload.Revision || TextRenderingParameters != payload.TextRenderingParameters ||
               (Effects.Count > 0) != (payload.Effects.Count > 0) || Window != payload.Window;
    }

    private bool SameEffects(TextPayload other)
    {
        if (Effects.Count != other.Effects.Count)
        {
            return false;
        }

        for (var i = 0; i < Effects.Count; i++)
        {
            if (Effects[i] != other.Effects[i])
            {
                return false;
            }
        }

        return true;
    }

    public bool Equals(TextPayload other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        return Equals(TextRenderingParameters, other.TextRenderingParameters) &&
               DesiredSize.Equals(other.DesiredSize) && Equals(TextLayout, other.TextLayout) && Revision == other.Revision &&
               Equals(Foreground, other.Foreground) && Equals(Background, other.Background) &&
               Equals(Stroke, other.Stroke) && SameEffects(other) && Window == other.Window &&
               ReferenceEquals(Placement, other.Placement) &&
               (Placement != null || LocalTransform == other.LocalTransform);   // a placement's matrix rides its slot
    }

    public override bool Equals(object obj)
    {
        if (obj is null) return false;
        if (ReferenceEquals(this, obj)) return true;
        if (obj.GetType() != GetType()) return false;
        return Equals((TextPayload)obj);
    }
}
