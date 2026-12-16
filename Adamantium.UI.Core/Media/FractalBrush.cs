using Adamantium.Mathematics;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Media;

/// <summary>A per-fragment Julia/Mandelbrot fill: iterates z = z²+C around <see cref="Center"/> at <see cref="Zoom"/>,
/// coloring <see cref="Color1"/> to <see cref="Color2"/>. <see cref="Animate"/> drifts <see cref="C"/> over time.</summary>
public sealed class FractalBrush : Brush
{
    public FractalBrush() { }

    // A frozen render snapshot (CreateClone) copies Animate but must NOT hold any morph clock - only a
    // LIVE brush is a real owner. Set true FIRST in CreateClone, before the clone's Animate is assigned.
    private bool _suppressClock;
    private readonly FlowClockHolds _clocks = new(static animations => animations.FractalClock);

    // PAINT, all of them: the fractal is fill-relative, so changing any of these re-colors the same pixels - never a
    // shape or layout change (see Brush.Opacity).
    public static readonly AdamantiumProperty FractalProperty = AdamantiumProperty.Register(nameof(Fractal),
        typeof(FractalType), typeof(FractalBrush), new PropertyMetadata(FractalType.Julia, PropertyMetadataOptions.AffectsPaint));

    public static readonly AdamantiumProperty CenterProperty = AdamantiumProperty.Register(nameof(Center),
        typeof(Vector2<double>), typeof(FractalBrush), new PropertyMetadata(new Vector2<double>(0, 0), PropertyMetadataOptions.AffectsPaint));

    public static readonly AdamantiumProperty CenterFineProperty = AdamantiumProperty.Register(nameof(CenterFine),
        typeof(Vector2<double>), typeof(FractalBrush), new PropertyMetadata(new Vector2<double>(0, 0), PropertyMetadataOptions.AffectsPaint));

    public static readonly AdamantiumProperty ZoomProperty = AdamantiumProperty.Register(nameof(Zoom),
        typeof(double), typeof(FractalBrush), new PropertyMetadata(1.0, PropertyMetadataOptions.AffectsPaint));

    public static readonly AdamantiumProperty IterationsProperty = AdamantiumProperty.Register(nameof(Iterations),
        typeof(int), typeof(FractalBrush), new PropertyMetadata(120, PropertyMetadataOptions.AffectsPaint));

    public static readonly AdamantiumProperty CProperty = AdamantiumProperty.Register(nameof(C),
        typeof(Vector2<double>), typeof(FractalBrush), new PropertyMetadata(new Vector2<double>(-0.8f, 0.156f), PropertyMetadataOptions.AffectsPaint));

    public static readonly AdamantiumProperty Color1Property = AdamantiumProperty.Register(nameof(Color1),
        typeof(Color), typeof(FractalBrush), new PropertyMetadata(new Color(11, 18, 43, 255), PropertyMetadataOptions.AffectsPaint));

    public static readonly AdamantiumProperty Color2Property = AdamantiumProperty.Register(nameof(Color2),
        typeof(Color), typeof(FractalBrush), new PropertyMetadata(new Color(34, 211, 238, 255), PropertyMetadataOptions.AffectsPaint));

    public static readonly AdamantiumProperty AnimateProperty = AdamantiumProperty.Register(nameof(Animate),
        typeof(bool), typeof(FractalBrush), new PropertyMetadata(false, PropertyMetadataOptions.AffectsPaint, OnAnimateChanged));

    public static readonly AdamantiumProperty MorphSpeedProperty = AdamantiumProperty.Register(nameof(MorphSpeed),
        typeof(double), typeof(FractalBrush), new PropertyMetadata(1.0, PropertyMetadataOptions.AffectsPaint, OnMorphSpeedChanged));

    public static readonly AdamantiumProperty FormulaProperty = AdamantiumProperty.Register(nameof(Formula),
        typeof(FractalFormula), typeof(FractalBrush), new PropertyMetadata(FractalFormula.Quadratic, PropertyMetadataOptions.AffectsPaint));

    public static readonly AdamantiumProperty PowerProperty = AdamantiumProperty.Register(nameof(Power),
        typeof(double), typeof(FractalBrush), new PropertyMetadata(2.0, PropertyMetadataOptions.AffectsPaint));

    /// <summary>The C-mode: Julia (C = a constant, the fragment is z0) or Mandelbrot (C = the fragment, z0 = 0). Orthogonal
    /// to <see cref="Formula"/>. Default Julia (the one that morphs). Ignored by <see cref="FractalFormula.Newton"/>.</summary>
    public FractalType Fractal
    {
        get => GetValue<FractalType>(FractalProperty);
        set
        {
            SetValue(FractalProperty, value);
        }
    }

    /// <summary>The iteration formula (Quadratic z²+c, Burning Ship, Tricorn, Celtic, Multibrot, Newton). Orthogonal to
    /// the <see cref="Fractal"/> C-mode, so each formula has a Julia and a Mandelbrot form. Default Quadratic.</summary>
    public FractalFormula Formula
    {
        get => GetValue<FractalFormula>(FormulaProperty);
        set
        {
            SetValue(FormulaProperty, value);
        }
    }

    /// <summary>The exponent d for <see cref="FractalFormula.Multibrot"/> (z^d+c): d=2 is the ordinary set, higher d gives
    /// (d−1)-fold "snowflake" symmetry. Ignored by the other formulas. Under <see cref="Animate"/> the Multibrot power
    /// breathes around this value instead of drifting C. Default 2.</summary>
    public double Power
    {
        get => GetValue<double>(PowerProperty);
        set
        {
            SetValue(PowerProperty, value);
        }
    }

    /// <summary>Complex-plane point at the center of the fill (pan). Default origin.</summary>
    public Vector2<double> Center
    {
        get => GetValue<Vector2<double>>(CenterProperty);
        set
        {
            SetValue(CenterProperty, value);
        }
    }

    /// <summary>The fine part of the center (shown = <see cref="Center"/> + this), keeping pan precision past double
    /// resolution at deep zoom. Zero by default.</summary>
    public Vector2<double> CenterFine
    {
        get => GetValue<Vector2<double>>(CenterFineProperty);
        set
        {
            SetValue(CenterFineProperty, value);
        }
    }

    /// <summary>Magnification. 1 shows the whole set; higher zooms in. Limited by float32 (~1e5).</summary>
    public double Zoom
    {
        get => GetValue<double>(ZoomProperty);
        set
        {
            SetValue(ZoomProperty, value);
        }
    }

    /// <summary>Max iterations before a point is deemed "inside" (detail + cost). Default 120.</summary>
    public int Iterations
    {
        get => GetValue<int>(IterationsProperty);
        set
        {
            SetValue(IterationsProperty, value);
        }
    }

    /// <summary>The Julia constant C (ignored for Mandelbrot). Small changes reshape the whole set - what auto-morph drifts.</summary>
    public Vector2<double> C
    {
        get => GetValue<Vector2<double>>(CProperty);
        set
        {
            SetValue(CProperty, value);
        }
    }

    /// <summary>Color at low escape counts (near/inside the set edge).</summary>
    public Color Color1
    {
        get => GetValue<Color>(Color1Property);
        set
        {
            SetValue(Color1Property, value);
        }
    }

    /// <summary>Color at high escape counts (the fast-escaping outside).</summary>
    public Color Color2
    {
        get => GetValue<Color>(Color2Property);
        set
        {
            SetValue(Color2Property, value);
        }
    }

    /// <summary>When true, <see cref="C"/> drifts on its own every frame so the (Julia) set morphs in real time. Ref-counts
    /// the morph clock of each instance drawing it, so its render loop keeps presenting while it's on.</summary>
    public bool Animate
    {
        get => GetValue<bool>(AnimateProperty);
        set
        {
            SetValue(AnimateProperty, value);
        }
    }

    // On the property, not its setter: a style, a binding or an inspector writes it without the setter.
    private static void OnAnimateChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not FractalBrush brush || brush._suppressClock) return;

        var animate = (bool)e.NewValue;
        if (animate) brush.GiveSpeed(brush.MorphSpeed);   // the speed first, before the phase starts advancing
        brush._clocks.Flow(animate);
    }

    private static void OnMorphSpeedChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is FractalBrush { _suppressClock: false, Animate: true } brush) brush.GiveSpeed((double)e.NewValue);
    }

    /// <summary>How fast the auto-morph drifts C. Default 1. Changing it while morphing accelerates/decelerates the current
    /// drift (the phase keeps its value and just advances faster/slower) - it never resets the morph.</summary>
    public double MorphSpeed
    {
        get => GetValue<double>(MorphSpeedProperty);
        set
        {
            SetValue(MorphSpeedProperty, value);
        }
    }

    /// <summary>The clock it flows with when an element draws it from code, which no property of the element holds - the
    /// element holds the clock itself. A brush set on a property flows with its element's instance's clock without one.
    /// </summary>
    public FlowClock Clock { get; set; }

    private void GiveSpeed(double speed)
    {
        _clocks.Speed = speed;
        if (Clock != null) Clock.Speed = speed;
    }

    // Each element drawing the brush holds its instance's clock while the brush flows.
    private protected override void OnOwnerJoined(AdamantiumComponent owner)
    {
        if (!_suppressClock && owner is IFundamentalUIComponent element) _clocks.Join(element);
    }

    private protected override void OnOwnerLeft(AdamantiumComponent owner)
    {
        if (!_suppressClock && owner is IFundamentalUIComponent element) _clocks.Leave(element);
    }

    /// <inheritdoc />
    /// <remarks>It morphs on, as this one does.</remarks>
    public override Brush Copy() => MakeCopy(suppressClock: false);

    // The frozen snapshot must not ref-count the shared morph clock.
    protected override Brush CreateClone() => MakeCopy(suppressClock: true);

    private FractalBrush MakeCopy(bool suppressClock) =>
        new()
        {
            _suppressClock = suppressClock,
            Fractal = Fractal,
            Formula = Formula,
            Power = Power,
            Center = Center,
            CenterFine = CenterFine,
            Zoom = Zoom,
            Iterations = Iterations,
            C = C,
            Color1 = Color1,
            Color2 = Color2,
            Animate = Animate,
            MorphSpeed = MorphSpeed,
            Opacity = Opacity
        };
}
