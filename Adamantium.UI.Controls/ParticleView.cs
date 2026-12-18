using System;
using Adamantium.Graphics.Particles;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>Particles drawn by the card: emitted over the view's box - its <see cref="Shape"/> stretched across it - as a
/// stream at <see cref="Rate"/> or a <see cref="Burst"/> at once, flying past its edges unless something above cuts them.
/// Lengths are in DIPs, times in seconds; it takes frames only while particles may be living, and no input.</summary>
public class ParticleView : MeasurableUIComponent, IParticleView
{
    // The particles' settings: each change redraws, and is copied for the system at the next frame.
    private static readonly AdamantiumPropertyGroup Settings =
        new(typeof(ParticleView), PropertyMetadataOptions.AffectsRender, OnSettingChanged);

    public static readonly AdamantiumProperty IsPlayingProperty = Settings.RegisterProperty(nameof(IsPlaying), typeof(bool), true);
    public static readonly AdamantiumProperty CapacityProperty = Settings.RegisterProperty(nameof(Capacity), typeof(int), 256);
    public static readonly AdamantiumProperty RateProperty = Settings.RegisterProperty(nameof(Rate), typeof(double), 0.0);
    public static readonly AdamantiumProperty ShapeProperty =
        Settings.RegisterProperty(nameof(Shape), typeof(ParticleShape), ParticleShape.Rectangle);
    public static readonly AdamantiumProperty DirectionProperty = Settings.RegisterProperty(nameof(Direction), typeof(double), -90.0);
    public static readonly AdamantiumProperty SpreadProperty = Settings.RegisterProperty(nameof(Spread), typeof(double), 180.0);
    public static readonly AdamantiumProperty SpeedMinProperty = Settings.RegisterProperty(nameof(SpeedMin), typeof(double), 60.0);
    public static readonly AdamantiumProperty SpeedMaxProperty = Settings.RegisterProperty(nameof(SpeedMax), typeof(double), 180.0);
    public static readonly AdamantiumProperty LifeMinProperty = Settings.RegisterProperty(nameof(LifeMin), typeof(double), 0.4);
    public static readonly AdamantiumProperty LifeMaxProperty = Settings.RegisterProperty(nameof(LifeMax), typeof(double), 0.8);
    public static readonly AdamantiumProperty SpinMinProperty = Settings.RegisterProperty(nameof(SpinMin), typeof(double), 0.0);
    public static readonly AdamantiumProperty SpinMaxProperty = Settings.RegisterProperty(nameof(SpinMax), typeof(double), 0.0);
    public static readonly AdamantiumProperty GravityProperty =
        Settings.RegisterProperty(nameof(Gravity), typeof(Vector2<double>), new Vector2<double>(0, 300));
    public static readonly AdamantiumProperty DragProperty = Settings.RegisterProperty(nameof(Drag), typeof(double), 2.0);
    public static readonly AdamantiumProperty TurbulenceProperty = Settings.RegisterProperty(nameof(Turbulence), typeof(double), 0.0);
    public static readonly AdamantiumProperty TurbulenceScaleProperty =
        Settings.RegisterProperty(nameof(TurbulenceScale), typeof(double), 0.02);
    public static readonly AdamantiumProperty SizeStartProperty = Settings.RegisterProperty(nameof(SizeStart), typeof(double), 6.0);
    public static readonly AdamantiumProperty SizeMiddleProperty = Settings.RegisterProperty(nameof(SizeMiddle), typeof(double), 4.0);
    public static readonly AdamantiumProperty SizeEndProperty = Settings.RegisterProperty(nameof(SizeEnd), typeof(double), 1.0);
    public static readonly AdamantiumProperty ColorStartProperty =
        Settings.RegisterProperty(nameof(ColorStart), typeof(Color), Color.FromRgba(255, 246, 192));
    public static readonly AdamantiumProperty ColorMiddleProperty =
        Settings.RegisterProperty(nameof(ColorMiddle), typeof(Color), Color.FromRgba(255, 160, 32));
    public static readonly AdamantiumProperty ColorEndProperty =
        Settings.RegisterProperty(nameof(ColorEnd), typeof(Color), Color.FromRgba(192, 32, 0));
    public static readonly AdamantiumProperty OpacityStartProperty = Settings.RegisterProperty(nameof(OpacityStart), typeof(double), 1.0);
    public static readonly AdamantiumProperty OpacityMiddleProperty = Settings.RegisterProperty(nameof(OpacityMiddle), typeof(double), 0.9);
    public static readonly AdamantiumProperty OpacityEndProperty = Settings.RegisterProperty(nameof(OpacityEnd), typeof(double), 0.0);
    public static readonly AdamantiumProperty MiddleProperty = Settings.RegisterProperty(nameof(Middle), typeof(double), 0.3);
    public static readonly AdamantiumProperty IsAdditiveProperty = Settings.RegisterProperty(nameof(IsAdditive), typeof(bool), false);
    public static readonly AdamantiumProperty SoftnessProperty = Settings.RegisterProperty(nameof(Softness), typeof(double), 0.6);
    public static readonly AdamantiumProperty LookProperty = Settings.RegisterProperty(nameof(Look), typeof(ParticleLook), ParticleLook.Disc);
    public static readonly AdamantiumProperty SeedProperty = Settings.RegisterProperty(nameof(Seed), typeof(int), 1);

    // The view's particle clock, and when it last asked for a burst: particles may live a life after that.
    private double _time;
    private double _burstAt = double.NegativeInfinity;
    private long _burst;
    private ParticleViewSettings _settings = new();
    private bool _settingsChanged = true;
    private Size<double> _settingsSize;
    private bool _isTicking;
    // The animations the ticker was added to, and their Resets then: a reset drops every ticker, and this one is added
    // again.
    private AnimationManager _tickingOn;
    private long _tickingSince;

    public ParticleView()
    {
        IsHitTestVisible = false;
    }

    /// <summary>Whether its particles are emitted and move; stopped, they stand where they are.</summary>
    public bool IsPlaying { get => GetValue<bool>(IsPlayingProperty); set => SetValue(IsPlayingProperty, value); }

    /// <summary>The most particles living at once: more asked for are not emitted.</summary>
    public int Capacity { get => GetValue<int>(CapacityProperty); set => SetValue(CapacityProperty, value); }

    /// <summary>Particles emitted a second as a stream; 0, the default, emits only bursts.</summary>
    public double Rate { get => GetValue<double>(RateProperty); set => SetValue(RateProperty, value); }

    /// <summary>What they start from, stretched across the view: a point at its center, a circle, a line along it, or
    /// its whole box - the default.</summary>
    public ParticleShape Shape { get => GetValue<ParticleShape>(ShapeProperty); set => SetValue(ShapeProperty, value); }

    /// <summary>In degrees clockwise from the right, the way they start moving: -90, the default, is up.</summary>
    public double Direction { get => GetValue<double>(DirectionProperty); set => SetValue(DirectionProperty, value); }

    /// <summary>In degrees, how far either side of <see cref="Direction"/> they may start: 180 any way at all.</summary>
    public double Spread { get => GetValue<double>(SpreadProperty); set => SetValue(SpreadProperty, value); }

    /// <summary>In DIPs a second, the least they start moving at.</summary>
    public double SpeedMin { get => GetValue<double>(SpeedMinProperty); set => SetValue(SpeedMinProperty, value); }

    /// <summary>In DIPs a second, the most they start moving at.</summary>
    public double SpeedMax { get => GetValue<double>(SpeedMaxProperty); set => SetValue(SpeedMaxProperty, value); }

    /// <summary>In seconds, the shortest a particle lives.</summary>
    public double LifeMin { get => GetValue<double>(LifeMinProperty); set => SetValue(LifeMinProperty, value); }

    /// <summary>In seconds, the longest a particle lives.</summary>
    public double LifeMax { get => GetValue<double>(LifeMaxProperty); set => SetValue(LifeMaxProperty, value); }

    /// <summary>In degrees a second, the least a particle turns at.</summary>
    public double SpinMin { get => GetValue<double>(SpinMinProperty); set => SetValue(SpinMinProperty, value); }

    /// <summary>In degrees a second, the most a particle turns at.</summary>
    public double SpinMax { get => GetValue<double>(SpinMaxProperty); set => SetValue(SpinMaxProperty, value); }

    /// <summary>In DIPs a second each second, what pulls them: down is positive Y.</summary>
    public Vector2<double> Gravity
    {
        get => GetValue<Vector2<double>>(GravityProperty);
        set => SetValue(GravityProperty, value);
    }

    /// <summary>How fast they slow down by themselves: the part of their speed lost a second, roughly.</summary>
    public double Drag { get => GetValue<double>(DragProperty); set => SetValue(DragProperty, value); }

    /// <summary>How hard a swirl pushes them about; 0 for none.</summary>
    public double Turbulence { get => GetValue<double>(TurbulenceProperty); set => SetValue(TurbulenceProperty, value); }

    /// <summary>How fine the swirl is: its whorls a DIP across, roughly; larger is finer.</summary>
    public double TurbulenceScale
    {
        get => GetValue<double>(TurbulenceScaleProperty);
        set => SetValue(TurbulenceScaleProperty, value);
    }

    /// <summary>In DIPs, how wide a particle is born.</summary>
    public double SizeStart { get => GetValue<double>(SizeStartProperty); set => SetValue(SizeStartProperty, value); }

    /// <summary>In DIPs, how wide it is at <see cref="Middle"/> of its life.</summary>
    public double SizeMiddle { get => GetValue<double>(SizeMiddleProperty); set => SetValue(SizeMiddleProperty, value); }

    /// <summary>In DIPs, how wide it is as it dies.</summary>
    public double SizeEnd { get => GetValue<double>(SizeEndProperty); set => SetValue(SizeEndProperty, value); }

    /// <summary>Its color born; the color's alpha is not used, <see cref="OpacityStart"/> is.</summary>
    public Color ColorStart { get => GetValue<Color>(ColorStartProperty); set => SetValue(ColorStartProperty, value); }

    /// <summary>Its color at <see cref="Middle"/> of its life.</summary>
    public Color ColorMiddle { get => GetValue<Color>(ColorMiddleProperty); set => SetValue(ColorMiddleProperty, value); }

    /// <summary>Its color as it dies.</summary>
    public Color ColorEnd { get => GetValue<Color>(ColorEndProperty); set => SetValue(ColorEndProperty, value); }

    /// <summary>How opaque it is born, 0 to 1.</summary>
    public double OpacityStart
    {
        get => GetValue<double>(OpacityStartProperty);
        set => SetValue(OpacityStartProperty, value);
    }

    /// <summary>How opaque it is at <see cref="Middle"/> of its life.</summary>
    public double OpacityMiddle
    {
        get => GetValue<double>(OpacityMiddleProperty);
        set => SetValue(OpacityMiddleProperty, value);
    }

    /// <summary>How opaque it is as it dies.</summary>
    public double OpacityEnd { get => GetValue<double>(OpacityEndProperty); set => SetValue(OpacityEndProperty, value); }

    /// <summary>Where in its life, 0 to 1, its middle size, color and opacity are.</summary>
    public double Middle { get => GetValue<double>(MiddleProperty); set => SetValue(MiddleProperty, value); }

    /// <summary>Whether their light is added to what is behind them, as sparks on a dark ground; else laid over it.</summary>
    public bool IsAdditive { get => GetValue<bool>(IsAdditiveProperty); set => SetValue(IsAdditiveProperty, value); }

    /// <summary>How much of a particle fades out toward its rim: near 0 a hard disc, 1 soft from its center.</summary>
    public double Softness { get => GetValue<double>(SoftnessProperty); set => SetValue(SoftnessProperty, value); }

    /// <summary>What a particle looks like: a disc, or a flame's tongue pointing the way it moves.</summary>
    public ParticleLook Look { get => GetValue<ParticleLook>(LookProperty); set => SetValue(LookProperty, value); }

    /// <summary>Where their randomness starts: two views with one seed scatter alike.</summary>
    public int Seed { get => GetValue<int>(SeedProperty); set => SetValue(SeedProperty, value); }

    /// <summary>Whether none can be living: no stream, and a life has passed since the last burst - as when it can be taken
    /// away without cutting any short.</summary>
    public bool IsQuiet => Rate <= 0 && _time - _burstAt > Math.Max(LifeMin, LifeMax);

    /// <summary>Emits <paramref name="count"/> particles at once, on top of the stream.</summary>
    public void Burst(int count)
    {
        if (count <= 0)
        {
            return;
        }

        _burst += count;
        _burstAt = _time;
        InvalidateRender(false);
        Tick();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // Drawn anew from the start: what it emitted before stayed with the drawing it left.
        _time = 0;
        _burst = 0;
        _burstAt = double.NegativeInfinity;
        Tick();
    }

    protected override void OnRender(IDrawingContext context)
    {
        base.OnRender(context);
        var area = new Rect(0, 0, RenderSize.Width, RenderSize.Height);
        if (_settingsChanged || _settingsSize != RenderSize)
        {
            _settings = TakeSettings(RenderSize);
            _settingsSize = RenderSize;
            _settingsChanged = false;
        }

        context.ForControl(this).DrawParticles(new ParticleMoment(_settings, area, _time, _burst));
    }

    // Each frame while particles may be living: streaming, or within a life of the last burst.
    private bool WantsFrames => IsAttachedToVisualTree && Visibility == Visibility.Visible && IsPlaying && !IsQuiet;

    private void Tick()
    {
        if (!WantsFrames || AnimationManager.Of(this) is not { } animations
            || _isTicking && ReferenceEquals(_tickingOn, animations) && _tickingSince == animations.Resets)
        {
            return;
        }

        _isTicking = true;
        _tickingOn = animations;
        _tickingSince = animations.Resets;
        var since = _tickingSince;
        animations.AddEndlessTicker(seconds =>
        {
            // One added again after a reset: the dropped one, were it called, leaves it to that one.
            if (!ReferenceEquals(animations, _tickingOn) || since != _tickingSince)
            {
                return true;
            }

            // The last frame is drawn too: in it the last particles die.
            _time += seconds;
            InvalidateRender(false);
            var goesOn = WantsFrames;
            _isTicking = goesOn;
            return !goesOn;
        });
    }

    private ParticleViewSettings TakeSettings(Size<double> size)
    {
        var direction = Direction * Math.PI / 180;
        return new ParticleViewSettings
        {
            Capacity = Math.Max(1, Capacity),
            Rate = IsPlaying ? (float)Rate : 0,
            Shape = Shape,
            ShapeSize = Shape switch
            {
                ParticleShape.Circle => new Vector3F((float)(Math.Min(size.Width, size.Height) / 2), 0, 0),
                ParticleShape.Line => new Vector3F((float)size.Width, 0, 0),
                _ => new Vector3F((float)size.Width, (float)size.Height, 0),
            },
            Space = ParticleSpace.World,
            Direction = new Vector3F((float)Math.Cos(direction), (float)Math.Sin(direction), 0),
            Spread = (float)Spread,
            SpeedMin = (float)SpeedMin,
            SpeedMax = (float)SpeedMax,
            LifeMin = (float)LifeMin,
            LifeMax = (float)LifeMax,
            SpinMin = (float)SpinMin,
            SpinMax = (float)SpinMax,
            Gravity = new Vector3F((float)Gravity.X, (float)Gravity.Y, 0),
            Drag = (float)Drag,
            Turbulence = (float)Turbulence,
            TurbulenceScale = (float)TurbulenceScale,
            SizeStart = (float)SizeStart,
            SizeMiddle = (float)SizeMiddle,
            SizeEnd = (float)SizeEnd,
            ColorStart = ToRgb(ColorStart),
            ColorMiddle = ToRgb(ColorMiddle),
            ColorEnd = ToRgb(ColorEnd),
            OpacityStart = (float)OpacityStart,
            OpacityMiddle = (float)OpacityMiddle,
            OpacityEnd = (float)OpacityEnd,
            Middle = (float)Middle,
            IsAdditive = IsAdditive,
            Softness = (float)Softness,
            Look = Look,
            Seed = unchecked((uint)Seed),
        };
    }

    // As the 2D renderer takes colors: their stored values, unconverted.
    private static Vector3F ToRgb(Color color) => new(color.R / 255f, color.G / 255f, color.B / 255f);

    private static void OnSettingChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is ParticleView view)
        {
            view._settingsChanged = true;
            view.Tick();
        }
    }
}
