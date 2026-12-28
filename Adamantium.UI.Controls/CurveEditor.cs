using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>A row of values as a smooth curve, its points at even steps from left to right and each dragged up and
/// down: a width along a length, a share by the hour. A press by a point takes it; the left and right arrows choose a
/// point, the up and down ones move it, farther with Shift.</summary>
/// <remarks>The curve never goes past the two values it lies between. <see cref="Values"/> is replaced whole by a
/// change, never written into.</remarks>
public class CurveEditor : Control
{
    private const double Inset = 7;
    private const double PointSize = 8;
    private const double ChosenSize = 11;
    private const int StepsBetween = 12;
    private const double FarSteps = 10;
    private const InputModifiers Shift = InputModifiers.LeftShift | InputModifiers.RightShift;

    public static readonly AdamantiumProperty ValuesProperty = AdamantiumProperty.Register(nameof(Values),
        typeof(IReadOnlyList<double>), typeof(CurveEditor), new PropertyMetadata(null,
            PropertyMetadataOptions.AffectsRender | PropertyMetadataOptions.BindsTwoWayByDefault, OnValuesChanged));

    public static readonly AdamantiumProperty MinimumProperty = AdamantiumProperty.Register(nameof(Minimum),
        typeof(double), typeof(CurveEditor), new PropertyMetadata(0.0, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty MaximumProperty = AdamantiumProperty.Register(nameof(Maximum),
        typeof(double), typeof(CurveEditor), new PropertyMetadata(1.0, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty StepProperty = AdamantiumProperty.Register(nameof(Step),
        typeof(double), typeof(CurveEditor), new PropertyMetadata(0.01));

    public static readonly AdamantiumProperty ChosenPointProperty = AdamantiumProperty.Register(nameof(ChosenPoint),
        typeof(int), typeof(CurveEditor),
        new PropertyMetadata(-1, PropertyMetadataOptions.AffectsRender, OnChosenPointChanged));

    public static readonly AdamantiumProperty StrokeProperty = AdamantiumProperty.Register(nameof(Stroke),
        typeof(Brush), typeof(CurveEditor), new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty FillProperty = AdamantiumProperty.Register(nameof(Fill),
        typeof(Brush), typeof(CurveEditor), new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty PointBrushProperty = AdamantiumProperty.Register(nameof(PointBrush),
        typeof(Brush), typeof(CurveEditor), new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty LineBrushProperty = AdamantiumProperty.Register(nameof(LineBrush),
        typeof(Brush), typeof(CurveEditor), new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender));

    private Pointer _dragging;
    private double _grabbedOff;

    /// <summary>The values at even steps, the first at the left edge, the last at the right one; null for no
    /// curve.</summary>
    public IReadOnlyList<double> Values
    {
        get => GetValue<IReadOnlyList<double>>(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    /// <summary>The value at the lower edge.</summary>
    public double Minimum
    {
        get => GetValue<double>(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    /// <summary>The value at the upper edge.</summary>
    public double Maximum
    {
        get => GetValue<double>(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>What a point is moved by; nought for no steps - the arrow keys move it by a hundredth of the height
    /// then.</summary>
    public double Step
    {
        get => GetValue<double>(StepProperty);
        set => SetValue(StepProperty, value);
    }

    /// <summary>The point the arrow keys move, from nought; -1 for none.</summary>
    public int ChosenPoint
    {
        get => GetValue<int>(ChosenPointProperty);
        set => SetValue(ChosenPointProperty, value);
    }

    /// <summary>The brush of the curve.</summary>
    public Brush Stroke
    {
        get => GetValue<Brush>(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    /// <summary>The brush of what lies under the curve.</summary>
    public Brush Fill
    {
        get => GetValue<Brush>(FillProperty);
        set => SetValue(FillProperty, value);
    }

    /// <summary>The brush of the points.</summary>
    public Brush PointBrush
    {
        get => GetValue<Brush>(PointBrushProperty);
        set => SetValue(PointBrushProperty, value);
    }

    /// <summary>The brush of the line at nought, where nought lies between the edges.</summary>
    public Brush LineBrush
    {
        get => GetValue<Brush>(LineBrushProperty);
        set => SetValue(LineBrushProperty, value);
    }

    /// <summary>Whether a point is being dragged. Values changed meanwhile are not settled yet;
    /// <see cref="InteractionEnded"/> says when they are.</summary>
    public bool IsInteracting => _dragging != null;

    /// <summary><see cref="Values"/> changed.</summary>
    public event EventHandler ValuesChanged;

    /// <summary><see cref="ChosenPoint"/> changed.</summary>
    public event EventHandler ChosenPointChanged;

    /// <summary>The point dragged was let go.</summary>
    public event EventHandler InteractionEnded;

    protected override AutomationPeer OnCreateAutomationPeer() => new CurveEditorAutomationPeer(this);

    /// <summary>Sets one of <see cref="Values"/>, brought to a step and held between the edges.</summary>
    public void SetValueAt(int point, double value)
    {
        if (Values is not { } values || point < 0 || point >= values.Count || !double.IsFinite(value))
            return;

        // Rounded past the noise of the steps' own multiplication.
        if (Step > 0)
            value = Math.Round(Math.Round(value / Step) * Step, 10);
        value = Math.Clamp(value, Math.Min(Minimum, Maximum), Math.Max(Minimum, Maximum));
        if (value.Equals(values[point]))
            return;

        var changed = new double[values.Count];
        for (var i = 0; i < changed.Length; i++)
            changed[i] = i == point ? value : values[i];
        SetCurrentValue(ValuesProperty, changed);
    }

    /// <summary>The curve's value at <paramref name="along"/>, from nought at the left to one at the right.</summary>
    internal double ValueAt(double along)
    {
        var values = Values;
        if (values.Count == 1)
            return values[0];

        var place = Math.Clamp(along, 0, 1) * (values.Count - 1);
        var from = Math.Min((int)place, values.Count - 2);
        var share = place - from;
        var step = values[from + 1] - values[from];
        var leaving = from > 0 ? SlopeOf(values[from] - values[from - 1], step) : step;
        var arriving = from + 2 < values.Count ? SlopeOf(step, values[from + 2] - values[from + 1]) : step;
        var square = share * share;
        var cube = square * share;
        return (2 * cube - 3 * square + 1) * values[from] + (cube - 2 * square + share) * leaving
            + (3 * square - 2 * cube) * values[from + 1] + (cube - square) * arriving;
    }

    /// <summary>Where a point is drawn.</summary>
    internal Vector2<double> PlaceOf(int point) => PlaceOf(
        Values.Count > 1 ? point / (Values.Count - 1.0) : 0.5, Values[point]);

    protected override void OnRender(IDrawingContext context)
    {
        base.OnRender(context);
        var session = context.ForControl(this);
        var size = RenderSize;
        if (session == null || size.Width <= 2 * Inset || size.Height <= 2 * Inset)
            return;

        // What is not painted is not pressed either.
        session.DrawRectangle(Background ?? Brushes.Transparent, new Rect(0, 0, size.Width, size.Height), CornerRadius);
        if (LineBrush != null && Minimum < 0 && Maximum > 0)
        {
            var at = PlaceOf(0, 0).Y;
            session.DrawLine(new Vector2<double>(Inset, at), new Vector2<double>(size.Width - Inset, at),
                new Pen(LineBrush, 1));
        }

        if (Values is not { Count: > 0 } values)
            return;

        if (Fill != null)
            session.DrawGeometry(Fill, OutlineOf(values.Count, true));
        if (Stroke != null)
            session.DrawGeometry(null, OutlineOf(values.Count, false), new Pen(Stroke, 2));
        for (var i = 0; i < values.Count; i++)
        {
            var place = PlaceOf(i);
            var across = i == ChosenPoint ? ChosenSize : PointSize;
            session.DrawEllipse(new Rect(place.X - across / 2, place.Y - across / 2, across, across),
                i == ChosenPoint ? Stroke : PointBrush, 0, 360, EllipseType.Sector);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_dragging != null || e.ChangedButton != MouseButtons.Left || Values is not { Count: > 0 } values)
            return;

        Focus();
        var at = e.GetPosition(this);
        var width = ActualWidth - 2 * Inset;
        var point = values.Count == 1 || width <= 0
            ? 0
            : Math.Clamp((int)Math.Round((at.X - Inset) / width * (values.Count - 1)), 0, values.Count - 1);
        SetCurrentValue(ChosenPointProperty, point);

        // Taken by the point itself, it stays under the pointer as it was; taken beside it, it comes there.
        var place = PlaceOf(point);
        _grabbedOff = Math.Abs(place.Y - at.Y) <= ChosenSize ? place.Y - at.Y : 0;
        _dragging = e.Pointer;
        e.Pointer.Capture(this);
        SetValueAt(point, ValueAtHeight(at.Y + _grabbedOff));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging == null || e.Pointer != _dragging)
            return;

        SetValueAt(ChosenPoint, ValueAtHeight(e.GetPosition(this).Y + _grabbedOff));
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging == null || e.Pointer != _dragging || e.ChangedButton != MouseButtons.Left)
            return;

        e.Pointer.Capture(null);
        LetGo();
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (e.Pointer == _dragging)
            LetGo();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        // Off the screen it takes no more of the pointer: the next press is another's.
        if (_dragging is { } pointer && ReferenceEquals(pointer.Captured, this))
            pointer.Capture(null);
        LetGo();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !IsEnabled || IsInteracting || Values is not { Count: > 0 } values)
            return;

        var up = e.Key switch
        {
            Key.UpArrow => 1,
            Key.DownArrow => -1,
            _ => 0
        };
        var chosen = Math.Clamp(ChosenPoint, 0, values.Count - 1);
        if (up != 0)
        {
            var step = Step > 0 ? Step : (Maximum - Minimum) / 100;
            SetCurrentValue(ChosenPointProperty, chosen);
            SetValueAt(chosen, values[chosen] + up * step * ((e.Modifiers & Shift) != 0 ? FarSteps : 1));
        }
        else if (e.Key is Key.LeftArrow or Key.RightArrow)
        {
            var next = ChosenPoint < 0 ? 0 : chosen + (e.Key == Key.LeftArrow ? -1 : 1);
            SetCurrentValue(ChosenPointProperty, Math.Clamp(next, 0, values.Count - 1));
        }
        else
        {
            return;
        }

        e.Handled = true;
    }

    private static void OnValuesChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var editor = (CurveEditor)component;
        if (editor.ChosenPoint >= (editor.Values?.Count ?? 0))
            editor.SetCurrentValue(ChosenPointProperty, -1);
        editor.ValuesChanged?.Invoke(editor, EventArgs.Empty);
    }

    private static void OnChosenPointChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var editor = (CurveEditor)component;
        editor.ChosenPointChanged?.Invoke(editor, EventArgs.Empty);
    }

    private void LetGo()
    {
        if (_dragging == null)
            return;

        _dragging = null;
        InteractionEnded?.Invoke(this, EventArgs.Empty);
    }

    // The slope through a value: none where the curve turns there, so it goes over no value given.
    private static double SlopeOf(double before, double after) =>
        before * after <= 0 ? 0 : 2 * before * after / (before + after);

    private double ValueAtHeight(double y)
    {
        var height = ActualHeight - 2 * Inset;
        return height > 0 ? Minimum + (ActualHeight - Inset - y) / height * (Maximum - Minimum) : Minimum;
    }

    private Vector2<double> PlaceOf(double along, double value)
    {
        var range = Maximum - Minimum;
        var share = range > 0 ? Math.Clamp((value - Minimum) / range, 0, 1) : 0;
        return new Vector2<double>(Inset + along * (ActualWidth - 2 * Inset),
            ActualHeight - Inset - share * (ActualHeight - 2 * Inset));
    }

    private StreamGeometry OutlineOf(int count, bool isFilled)
    {
        var steps = Math.Max((count - 1) * StepsBetween, 1);
        var geometry = new StreamGeometry();
        var start = isFilled ? new Vector2<double>(Inset, ActualHeight - Inset) : PlaceOf(0, ValueAt(0));
        var figure = geometry.Open().BeginFigure(start, isFilled, isFilled);
        for (var i = isFilled ? 0 : 1; i <= steps; i++)
            figure.LineTo(PlaceOf(i / (double)steps, ValueAt(i / (double)steps)));

        if (isFilled)
            figure.LineTo(new Vector2<double>(ActualWidth - Inset, ActualHeight - Inset));
        return geometry;
    }
}
