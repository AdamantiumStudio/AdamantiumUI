using System;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Controls.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>A circular progress gauge: an accent arc swept to <see cref="Percentage"/> over a dim ring. Always square;
/// setting only Width or Height is enough. The linear variant is <see cref="ProgressBar"/>.</summary>
public class RingProgressBar : RangeBase
{
    private Ellipse _indicator;      // PART_Indicator - the accent arc swept to Percentage

    public static readonly AdamantiumProperty RingThicknessProperty = AdamantiumProperty.Register(nameof(RingThickness),
        typeof(double), typeof(RingProgressBar), new PropertyMetadata(5.0, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty ShowValueTextProperty = AdamantiumProperty.Register(nameof(ShowValueText),
        typeof(bool), typeof(RingProgressBar), new PropertyMetadata(false));

    public static readonly AdamantiumProperty ValueTextProperty = AdamantiumProperty.Register(nameof(ValueText),
        typeof(string), typeof(RingProgressBar), new PropertyMetadata("0%"));

    public static readonly AdamantiumProperty StartPositionProperty = AdamantiumProperty.Register(nameof(StartPosition),
        typeof(RingStartPosition), typeof(RingProgressBar), new PropertyMetadata(RingStartPosition.Top, OnStartPositionChanged));

    public static readonly AdamantiumProperty DirectionProperty = AdamantiumProperty.Register(nameof(Direction),
        typeof(SweepDirection), typeof(RingProgressBar), new PropertyMetadata(SweepDirection.Clockwise, OnDirectionChanged));

    public static readonly AdamantiumProperty IndicatorBrushProperty = AdamantiumProperty.Register(
        nameof(IndicatorBrush), typeof(Brush), typeof(RingProgressBar), new PropertyMetadata(null));

    public static readonly AdamantiumProperty DiameterProperty = AdamantiumProperty.Register(nameof(Diameter),
        typeof(double), typeof(RingProgressBar), new PropertyMetadata(0.0, PropertyMetadataOptions.AffectsMeasure));

    static RingProgressBar()
    {
        // Progress convention: 0..100 (vs RangeBase's 0..1). A metadata default, NOT a constructor set - a set writes Local
        // priority, which outranks and permanently masks a {Binding}/Style/Trigger on Maximum.
        MaximumProperty.OverrideMetadata(typeof(RingProgressBar), new PropertyMetadata(100.0));
    }

    /// <summary>The size of the ring while neither <c>Width</c> nor <c>Height</c> is set; the theme gives it. Either of
    /// them makes it larger or smaller.</summary>
    public double Diameter
    {
        get => GetValue<double>(DiameterProperty);
        set => SetValue(DiameterProperty, value);
    }

    /// <summary>Stroke width of both the track ring and the accent arc, in DIPs.</summary>
    public double RingThickness
    {
        get => GetValue<double>(RingThicknessProperty);
        set => SetValue(RingThicknessProperty, value);
    }

    public Brush IndicatorBrush
    {
        get => GetValue<Brush>(IndicatorBrushProperty);
        set => SetValue(IndicatorBrushProperty, value);
    }

    /// <summary>Show the filled percentage centered inside the ring.</summary>
    public bool ShowValueText
    {
        get => GetValue<bool>(ShowValueTextProperty);
        set => SetValue(ShowValueTextProperty, value);
    }

    /// <summary>The filled percentage as text (e.g. "42%") - the template binds the center label to it. Read-only output.</summary>
    public string ValueText
    {
        get => GetValue<string>(ValueTextProperty);
        private set => SetValue(ValueTextProperty, value);
    }

    /// <summary>Clock position of the arc's 0% end.</summary>
    public RingStartPosition StartPosition
    {
        get => GetValue<RingStartPosition>(StartPositionProperty);
        set => SetValue(StartPositionProperty, value);
    }

    /// <summary>Which way the arc grows from <see cref="StartPosition"/> as the value rises.</summary>
    public SweepDirection Direction
    {
        get => GetValue<SweepDirection>(DirectionProperty);
        set => SetValue(DirectionProperty, value);
    }

    /// <summary>Filled fraction, 0..1: (Value - Minimum) / (Maximum - Minimum); 0 when the range is empty.</summary>
    public double Percentage => Maximum > Minimum ? (Value - Minimum) / (Maximum - Minimum) : 0.0;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _indicator = GetTemplateChild("PART_Indicator") as Ellipse;
        UpdateIndicator();
    }

    protected override void OnValueChanged(double oldValue, double newValue) => UpdateIndicator();

    // A pure range rescale (Minimum/Maximum) shifts Percentage even when Value is unchanged - OnValueChanged alone misses it.
    protected override void OnLimitsChanged() => UpdateIndicator();

    private static void OnStartPositionChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is RingProgressBar r) r.UpdateIndicator();
    }

    private static void OnDirectionChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is RingProgressBar r) r.UpdateIndicator();
    }

    // Round to a square: the side is whichever of Width/Height the consumer set (both -> the smaller; neither -> the
    // Diameter), reported on BOTH axes and used to measure the template. A Shape sizes its render rect to the space it
    // is measured with, so measuring against the square keeps the ring's Ellipses in step with the control instead of
    // painting to the (possibly unbounded) available space.
    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        var w = Width;
        var h = Height;
        double side;
        if (!double.IsNaN(w) && !double.IsNaN(h)) side = Math.Min(w, h);
        else if (!double.IsNaN(w)) side = w;
        else if (!double.IsNaN(h)) side = h;
        else side = Math.Max(Diameter, MinWidth);

        var square = new Size<double>(side, side);
        base.MeasureOverride(square);
        return square;
    }

    // Sweep the arc to Percentage from StartPosition, Direction its way round, and refresh the center label.
    // Size-independent, so - unlike a linear fill - this needs no arrange.
    private void UpdateIndicator()
    {
        var fraction = Math.Clamp(Percentage, 0.0, 1.0);
        ValueText = $"{Math.Round(fraction * 100)}%";

        if (_indicator == null) return;
        _indicator.StartAngle = StartPosition switch
        {
            RingStartPosition.Right => 0.0,
            RingStartPosition.Bottom => 90.0,
            RingStartPosition.Left => 180.0,
            _ => 270.0,   // Top
        };
        var way = Direction == SweepDirection.CounterClockwise ? -1.0 : 1.0;
        // Nothing swept is 0 either way, not -0.
        _indicator.SweepAngle = fraction == 0 ? 0 : way * fraction * 360.0;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ProgressBarAutomationPeer(this);
}
