using Adamantium.Mathematics;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Animation;

namespace Adamantium.UI.Audio;

/// <summary>How loud a sound is, as a mixer's meter shows it: <see cref="RangeBase.Value"/> is the level in decibels
/// - 0 the full scale - between <see cref="RangeLimitsBase.Minimum"/> and <see cref="RangeLimitsBase.Maximum"/>, given
/// as often as it is measured. The bar rises to it at once and falls slowly, in <see cref="LevelBrush"/> up to
/// <see cref="WarningLevel"/>, <see cref="WarningBrush"/> up to <see cref="ClipLevel"/> and <see cref="ClipBrush"/>
/// above; the highest level holds a moment as a line over it. It draws each frame only while the bar falls.</summary>
public class LevelMeter : RangeBase
{
    // Decibels a second.
    private const double FallRate = 24;
    private const double PeakFallRate = 12;

    // Seconds.
    private const double PeakHold = 1.5;

    private double _peakAge;
    private bool _isTicking;

    static LevelMeter()
    {
        AddStyleSetToThemes<Themes.LevelMeterStyleSet>();
        // Defaults only: the bases' callbacks are chained in.
        MinimumProperty.OverrideMetadata(typeof(LevelMeter), new PropertyMetadata(-60.0));
        MaximumProperty.OverrideMetadata(typeof(LevelMeter), new PropertyMetadata(6.0));
        ValueProperty.OverrideMetadata(typeof(LevelMeter), new PropertyMetadata(-60.0));
    }

    public static readonly AdamantiumProperty OrientationProperty = AdamantiumProperty.Register(nameof(Orientation),
        typeof(Orientation), typeof(LevelMeter),
        new PropertyMetadata(Orientation.Vertical, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty WarningLevelProperty = AdamantiumProperty.Register(nameof(WarningLevel),
        typeof(double), typeof(LevelMeter), new PropertyMetadata(-6.0, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty ClipLevelProperty = AdamantiumProperty.Register(nameof(ClipLevel),
        typeof(double), typeof(LevelMeter), new PropertyMetadata(0.0, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty TrackBrushProperty = AdamantiumProperty.Register(nameof(TrackBrush),
        typeof(Brush), typeof(LevelMeter), new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty LevelBrushProperty = AdamantiumProperty.Register(nameof(LevelBrush),
        typeof(Brush), typeof(LevelMeter), new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty WarningBrushProperty = AdamantiumProperty.Register(nameof(WarningBrush),
        typeof(Brush), typeof(LevelMeter), new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty ClipBrushProperty = AdamantiumProperty.Register(nameof(ClipBrush),
        typeof(Brush), typeof(LevelMeter), new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty PeakBrushProperty = AdamantiumProperty.Register(nameof(PeakBrush),
        typeof(Brush), typeof(LevelMeter), new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty ShownLevelProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(ShownLevel), typeof(double), typeof(LevelMeter), new PropertyMetadata(-60.0));

    public static readonly AdamantiumProperty PeakLevelProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(PeakLevel), typeof(double), typeof(LevelMeter), new PropertyMetadata(-60.0));

    /// <summary>Up from the bottom, or right from the left.</summary>
    public Orientation Orientation
    {
        get => GetValue<Orientation>(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    /// <summary>Where <see cref="WarningBrush"/> begins, in decibels.</summary>
    public double WarningLevel
    {
        get => GetValue<double>(WarningLevelProperty);
        set => SetValue(WarningLevelProperty, value);
    }

    /// <summary>Where <see cref="ClipBrush"/> begins, in decibels.</summary>
    public double ClipLevel
    {
        get => GetValue<double>(ClipLevelProperty);
        set => SetValue(ClipLevelProperty, value);
    }

    /// <summary>Behind the bar, its full length.</summary>
    public Brush TrackBrush
    {
        get => GetValue<Brush>(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public Brush LevelBrush
    {
        get => GetValue<Brush>(LevelBrushProperty);
        set => SetValue(LevelBrushProperty, value);
    }

    public Brush WarningBrush
    {
        get => GetValue<Brush>(WarningBrushProperty);
        set => SetValue(WarningBrushProperty, value);
    }

    public Brush ClipBrush
    {
        get => GetValue<Brush>(ClipBrushProperty);
        set => SetValue(ClipBrushProperty, value);
    }

    /// <summary>The line of the highest level; none where null.</summary>
    public Brush PeakBrush
    {
        get => GetValue<Brush>(PeakBrushProperty);
        set => SetValue(PeakBrushProperty, value);
    }

    /// <summary>Where the bar stands, in decibels: the level, or above it while it falls.</summary>
    public double ShownLevel
    {
        get => GetValue<double>(ShownLevelProperty);
        private set => SetReadOnlyValue(ShownLevelProperty, value);
    }

    /// <summary>The highest level lately, in decibels, held a moment before it falls.</summary>
    public double PeakLevel
    {
        get => GetValue<double>(PeakLevelProperty);
        private set => SetReadOnlyValue(PeakLevelProperty, value);
    }

    /// <summary>One frame of <paramref name="seconds"/>: the bar and the peak fall toward the level; false once both
    /// stand on it.</summary>
    internal bool Advance(double seconds)
    {
        var level = Value;
        ShownLevel = Math.Max(level, ShownLevel - FallRate * seconds);
        _peakAge += seconds;
        if (_peakAge > PeakHold)
        {
            PeakLevel = Math.Max(ShownLevel, PeakLevel - PeakFallRate * seconds);
        }

        InvalidateRender(false);
        return ShownLevel > level || PeakLevel > ShownLevel;
    }

    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        if (double.IsNaN(newValue))
        {
            return;
        }

        if (newValue >= ShownLevel)
        {
            ShownLevel = newValue;
        }

        if (newValue >= PeakLevel)
        {
            PeakLevel = newValue;
            _peakAge = 0;
        }

        InvalidateRender(false);
        Tick();
    }

    protected override void OnLimitsChanged()
    {
        // A new scale starts from the level as it is.
        base.OnLimitsChanged();
        ShownLevel = Value;
        PeakLevel = Value;
        InvalidateRender(false);
    }

    protected override void OnRender(IDrawingContext context)
    {
        base.OnRender(context);
        var session = context.ForControl(this);
        var size = RenderSize;
        if (session == null || size.Width <= 0 || size.Height <= 0 || Maximum <= Minimum)
        {
            return;
        }

        var isVertical = Orientation == Orientation.Vertical;
        var length = isVertical ? size.Height : size.Width;
        if (TrackBrush != null)
        {
            session.DrawRectangle(TrackBrush, new Rect(0, 0, size.Width, size.Height));
        }

        var shown = ShownLevel;
        Lit(session, LevelBrush, Minimum, Math.Min(shown, WarningLevel), length, size);
        Lit(session, WarningBrush, WarningLevel, Math.Min(shown, ClipLevel), length, size);
        Lit(session, ClipBrush, ClipLevel, shown, length, size);

        if (PeakBrush != null && PeakLevel > Minimum)
        {
            var at = Math.Min(length - 2, Fraction(PeakLevel) * length);
            session.DrawRectangle(PeakBrush, isVertical
                ? new Rect(0, size.Height - at - 2, size.Width, 2)
                : new Rect(at, 0, 2, size.Height));
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ProgressBarAutomationPeer(this);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Tick();
    }

    // The part of the bar from one level to another, in its brush.
    private void Lit(IDrawingSession session, Brush brush, double from, double to, double length, Size<double> size)
    {
        if (brush == null || to <= from)
        {
            return;
        }

        var start = Fraction(from) * length;
        var end = Fraction(to) * length;
        if (end <= start)
        {
            return;
        }

        session.DrawRectangle(brush, Orientation == Orientation.Vertical
            ? new Rect(0, size.Height - end, size.Width, end - start)
            : new Rect(start, 0, end - start, size.Height));
    }

    private double Fraction(double level) => Math.Clamp((level - Minimum) / (Maximum - Minimum), 0, 1);

    // On the heartbeat while the bar or the peak falls; not while they stand.
    private void Tick()
    {
        if (_isTicking || !IsAttachedToVisualTree || (ShownLevel <= Value && PeakLevel <= ShownLevel))
        {
            return;
        }

        _isTicking = true;
        AddEndlessTicker(seconds =>
        {
            var goesOn = IsAttachedToVisualTree && Advance(seconds);
            _isTicking = goesOn;
            return !goesOn;
        });
    }
}
