using Adamantium.Mathematics;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;

namespace Adamantium.UI.Audio;

/// <summary>A keyboard's keys as a piano has them: the white ones side by side across the whole width, the black ones
/// over the gaps between them, narrower and shorter.</summary>
public class PianoKeyPanel : Panel
{
    public static readonly AdamantiumProperty WhiteKeyWidthProperty = AdamantiumProperty.Register(nameof(WhiteKeyWidth),
        typeof(double), typeof(PianoKeyPanel), new PropertyMetadata(24.0, PropertyMetadataOptions.AffectsMeasure));

    public static readonly AdamantiumProperty KeyHeightProperty = AdamantiumProperty.Register(nameof(KeyHeight),
        typeof(double), typeof(PianoKeyPanel), new PropertyMetadata(72.0, PropertyMetadataOptions.AffectsMeasure));

    public static readonly AdamantiumProperty BlackKeyWidthProperty = AdamantiumProperty.Register(nameof(BlackKeyWidth),
        typeof(double), typeof(PianoKeyPanel), new PropertyMetadata(0.6, PropertyMetadataOptions.AffectsArrange));

    public static readonly AdamantiumProperty BlackKeyHeightProperty = AdamantiumProperty.Register(nameof(BlackKeyHeight),
        typeof(double), typeof(PianoKeyPanel), new PropertyMetadata(0.62, PropertyMetadataOptions.AffectsArrange));

    /// <summary>A white key's width when the panel is given no width to fill.</summary>
    public double WhiteKeyWidth
    {
        get => GetValue<double>(WhiteKeyWidthProperty);
        set => SetValue(WhiteKeyWidthProperty, value);
    }

    /// <summary>The keys' height when the panel is given no height to fill.</summary>
    public double KeyHeight
    {
        get => GetValue<double>(KeyHeightProperty);
        set => SetValue(KeyHeightProperty, value);
    }

    /// <summary>A black key's width, as a part of a white key's.</summary>
    public double BlackKeyWidth
    {
        get => GetValue<double>(BlackKeyWidthProperty);
        set => SetValue(BlackKeyWidthProperty, value);
    }

    /// <summary>A black key's height, as a part of a white key's.</summary>
    public double BlackKeyHeight
    {
        get => GetValue<double>(BlackKeyHeightProperty);
        set => SetValue(BlackKeyHeightProperty, value);
    }

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        var whites = WhiteCount();
        var width = double.IsInfinity(availableSize.Width) ? whites * WhiteKeyWidth : availableSize.Width;
        var height = double.IsInfinity(availableSize.Height) ? KeyHeight : availableSize.Height;
        var white = whites > 0 ? width / whites : 0;
        foreach (var child in Children)
        {
            var isBlack = child is PianoKey { IsBlack: true };
            child.Measure(isBlack
                ? new Size<double>(white * BlackKeyWidth, height * BlackKeyHeight)
                : new Size<double>(white, height));
        }

        return new Size<double>(width, height);
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        var whites = WhiteCount();
        var white = whites > 0 ? finalSize.Width / whites : 0;
        var blackWidth = white * BlackKeyWidth;
        var blackHeight = finalSize.Height * BlackKeyHeight;
        var x = 0.0;
        foreach (var child in Children)
        {
            if (child is PianoKey { IsBlack: true })
            {
                child.Arrange(new Rect(x - blackWidth / 2, 0, blackWidth, blackHeight));
            }
            else
            {
                child.Arrange(new Rect(x, 0, white, finalSize.Height));
                x += white;
            }
        }

        return finalSize;
    }

    private int WhiteCount()
    {
        var count = 0;
        foreach (var child in Children)
        {
            if (child is not PianoKey { IsBlack: true })
            {
                count++;
            }
        }

        return count;
    }
}
