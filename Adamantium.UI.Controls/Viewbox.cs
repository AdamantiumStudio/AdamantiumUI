using System;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls;

/// <summary>Scales its child to fit per <see cref="Stretch"/> and <see cref="StretchDirection"/>. It owns the child's
/// <see cref="UIComponent.RenderTransform"/>; wrap the child to use your own.</summary>
public class Viewbox : Decorator
{
    public static readonly AdamantiumProperty StretchProperty = AdamantiumProperty.Register(nameof(Stretch),
        typeof(Stretch), typeof(Viewbox), new PropertyMetadata(Stretch.Uniform,
            PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsArrange));

    public static readonly AdamantiumProperty StretchDirectionProperty = AdamantiumProperty.Register(nameof(StretchDirection),
        typeof(StretchDirection), typeof(Viewbox), new PropertyMetadata(StretchDirection.Both,
            PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsArrange));

    private readonly Transform _scale = new();   // one reused transform - avoids allocating (and re-promoting) each arrange

    /// <summary>How the child is resized to fill the Viewbox. Default <see cref="Stretch.Uniform"/>.</summary>
    public Stretch Stretch
    {
        get => GetValue<Stretch>(StretchProperty);
        set => SetValue(StretchProperty, value);
    }

    /// <summary>Whether the child may be scaled up, down, or both. Default <see cref="StretchDirection.Both"/>.</summary>
    public StretchDirection StretchDirection
    {
        get => GetValue<StretchDirection>(StretchDirectionProperty);
        set => SetValue(StretchDirectionProperty, value);
    }

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        var child = Child;
        if (child == null) return new Size<double>(0, 0);

        // Measure the child unconstrained for its natural size, then report the size it will occupy once scaled to fit.
        child.Measure(new Size<double>(double.PositiveInfinity, double.PositiveInfinity));
        var natural = child.DesiredSize;
        var (sx, sy) = ComputeScale(availableSize, natural);
        return new Size<double>(natural.Width * sx, natural.Height * sy);
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        var child = Child;
        if (child == null) return finalSize;

        var natural = child.DesiredSize;
        var (sx, sy) = ComputeScale(finalSize, natural);

        // Lay the child out at its natural size and scale it about its top-left via the render transform, placed so the
        // scaled child is centered in the slot - as WPF centers a Viewbox's content in room it does not fill.
        if (!ReferenceEquals(child.RenderTransform, _scale)) child.RenderTransform = _scale;
        child.RenderTransformOrigin = default;   // (0,0): scale about the top-left, so the child grows into the slot
        _scale.ScaleX = sx;
        _scale.ScaleY = sy;
        var x = (finalSize.Width - natural.Width * sx) / 2;
        var y = (finalSize.Height - natural.Height * sy) / 2;
        child.Arrange(new Rect(x, y, natural.Width, natural.Height));

        return finalSize;
    }

    // The per-axis scale that maps the content size into the available size for the current Stretch, then clamped by
    // StretchDirection. Mirrors Image.CalculateScaling (WPF's Viewbox.ComputeScaleFactor).
    private (double X, double Y) ComputeScale(Size<double> available, Size<double> content)
    {
        var scaleX = 1.0;
        var scaleY = 1.0;

        var hasWidth = !double.IsPositiveInfinity(available.Width);
        var hasHeight = !double.IsPositiveInfinity(available.Height);

        if (Stretch != Stretch.None && (hasWidth || hasHeight))
        {
            scaleX = content.Width == 0 ? 0.0 : available.Width / content.Width;
            scaleY = content.Height == 0 ? 0.0 : available.Height / content.Height;

            if (!hasWidth) scaleX = scaleY;            // an unconstrained axis follows the constrained one (keep aspect)
            else if (!hasHeight) scaleY = scaleX;
            else
            {
                switch (Stretch)
                {
                    case Stretch.Uniform: scaleX = scaleY = Math.Min(scaleX, scaleY); break;
                    case Stretch.UniformToFill: scaleX = scaleY = Math.Max(scaleX, scaleY); break;
                    case Stretch.Fill: break;   // independent x/y - fills, aspect not preserved
                }
            }

            switch (StretchDirection)
            {
                case StretchDirection.UpOnly: scaleX = Math.Max(1.0, scaleX); scaleY = Math.Max(1.0, scaleY); break;
                case StretchDirection.DownOnly: scaleX = Math.Min(1.0, scaleX); scaleY = Math.Min(1.0, scaleY); break;
                case StretchDirection.None: scaleX = scaleY = 1.0; break;
                case StretchDirection.Both: break;
            }
        }

        return (scaleX, scaleY);
    }
}
