using System;
using System.Linq;
using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>A zoom and pan viewport: content scaled by a layout transform inside a <see cref="ScrollViewer"/>; the wheel
/// zooms toward the cursor, dragging pans. Scale and offset are two-way bindable.</summary>
public class ZoomBox : ContentControl
{
    // How far an arrow scrolls for a whole step of a marker: 40 a press, 400 with Shift.
    private const double KeyScroll = 4000;

    private ScrollViewer _scroll;
    private ContentPresenter _surface;
    private readonly Transform _scale = new();   // reused as the surface's LayoutTransform (a fresh one would re-promote each change)
    private bool _syncingOffset;                 // guards the ScrollViewer <-> OffsetX/Y two-way sync from bouncing
    private Vector2<double>? _pendingOffset;             // zoom-to-cursor target, applied once the extent reflects the new scale

    private readonly EasedValue _zoom;
    private Vector2<double> _zoomAnchorViewport;
    private Vector2<double> _zoomAnchorContent;
    private bool _fitting;                       // the scale set to fit the content, which leaves FitsContent on
    // What the theme puts between the room inside the box and the scroll viewer's view, learned as it is arranged: the
    // fit worked out in the measure is the one the view then shows, not one the arrange takes back.
    private Size<double> _frameAroundView;
    private bool _followingScale;                // Zoom taking up the scale, not asking for a zoom of its own

    public static readonly AdamantiumProperty ScaleXProperty = AdamantiumProperty.Register(nameof(ScaleX),
        typeof(double), typeof(ZoomBox),
        new PropertyMetadata(1.0, PropertyMetadataOptions.BindsTwoWayByDefault, OnScaleChanged));

    public static readonly AdamantiumProperty ScaleYProperty = AdamantiumProperty.Register(nameof(ScaleY),
        typeof(double), typeof(ZoomBox),
        new PropertyMetadata(1.0, PropertyMetadataOptions.BindsTwoWayByDefault, OnScaleChanged));

    public static readonly AdamantiumProperty MinScaleProperty = AdamantiumProperty.Register(nameof(MinScale),
        typeof(double), typeof(ZoomBox), new PropertyMetadata(0.1, OnScaleLimitChanged));

    public static readonly AdamantiumProperty MaxScaleProperty = AdamantiumProperty.Register(nameof(MaxScale),
        typeof(double), typeof(ZoomBox), new PropertyMetadata(10.0, OnScaleLimitChanged));

    public static readonly AdamantiumProperty ZoomProperty = AdamantiumProperty.Register(nameof(Zoom),
        typeof(double), typeof(ZoomBox),
        new PropertyMetadata(1.0, PropertyMetadataOptions.BindsTwoWayByDefault, OnZoomChanged));

    public static readonly AdamantiumProperty FitsContentProperty = AdamantiumProperty.Register(nameof(FitsContent),
        typeof(bool), typeof(ZoomBox),
        new PropertyMetadata(false, PropertyMetadataOptions.BindsTwoWayByDefault, OnFitsContentChanged));

    public static readonly AdamantiumProperty ZoomInCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(ZoomInCommand), typeof(AdamantiumCommand), typeof(ZoomBox), new PropertyMetadata(null));

    public static readonly AdamantiumProperty ZoomOutCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(ZoomOutCommand), typeof(AdamantiumCommand), typeof(ZoomBox), new PropertyMetadata(null));

    public static readonly AdamantiumProperty ResetZoomCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(ResetZoomCommand), typeof(AdamantiumCommand), typeof(ZoomBox), new PropertyMetadata(null));

    public static readonly AdamantiumProperty FitContentCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(FitContentCommand), typeof(AdamantiumCommand), typeof(ZoomBox), new PropertyMetadata(null));

    public static readonly AdamantiumProperty ZoomPositionProperty = AdamantiumProperty.Register(nameof(ZoomPosition),
        typeof(double), typeof(ZoomBox),
        new PropertyMetadata(0.5, PropertyMetadataOptions.BindsTwoWayByDefault, OnZoomPositionChanged));

    public static readonly AdamantiumProperty ZoomStepProperty = AdamantiumProperty.Register(nameof(ZoomStep),
        typeof(double), typeof(ZoomBox), new PropertyMetadata(1.2));

    public static readonly AdamantiumProperty ZoomSmoothRateProperty = AdamantiumProperty.Register(nameof(ZoomSmoothRate),
        typeof(double), typeof(ZoomBox), new PropertyMetadata(10.0));

    public static readonly AdamantiumProperty ZoomWithWheelProperty = AdamantiumProperty.Register(nameof(ZoomWithWheel),
        typeof(bool), typeof(ZoomBox), new PropertyMetadata(true));

    public static readonly AdamantiumProperty OffsetXProperty = AdamantiumProperty.Register(nameof(OffsetX),
        typeof(double), typeof(ZoomBox),
        new PropertyMetadata(0.0, PropertyMetadataOptions.BindsTwoWayByDefault, OnOffsetChanged));

    public static readonly AdamantiumProperty OffsetYProperty = AdamantiumProperty.Register(nameof(OffsetY),
        typeof(double), typeof(ZoomBox),
        new PropertyMetadata(0.0, PropertyMetadataOptions.BindsTwoWayByDefault, OnOffsetChanged));

    public static readonly AdamantiumProperty PanningModeProperty = AdamantiumProperty.Register(nameof(PanningMode),
        typeof(PanningMode), typeof(ZoomBox), new PropertyMetadata(PanningMode.Both, OnPanningModeChanged));

    /// <summary>Horizontal zoom factor (1 = 100%). Bindable two-way.</summary>
    public double ScaleX { get => GetValue<double>(ScaleXProperty); set => SetValue(ScaleXProperty, value); }

    /// <summary>Vertical zoom factor (1 = 100%). Bindable two-way.</summary>
    public double ScaleY { get => GetValue<double>(ScaleYProperty); set => SetValue(ScaleYProperty, value); }

    /// <summary>Lower zoom clamp for the wheel gesture. Default 0.1.</summary>
    public double MinScale { get => GetValue<double>(MinScaleProperty); set => SetValue(MinScaleProperty, value); }

    /// <summary>Upper zoom clamp for the wheel gesture. Default 10.</summary>
    public double MaxScale { get => GetValue<double>(MaxScaleProperty); set => SetValue(MaxScaleProperty, value); }

    /// <summary>Zoom multiplier per wheel notch. Default 1.2.</summary>
    public double ZoomStep { get => GetValue<double>(ZoomStepProperty); set => SetValue(ZoomStepProperty, value); }

    /// <summary>Wheel-zoom ease-to-target rate per second - higher snaps to the target scale sooner, lower glides longer.
    /// Default 10.</summary>
    public double ZoomSmoothRate { get => GetValue<double>(ZoomSmoothRateProperty); set => SetValue(ZoomSmoothRateProperty, value); }

    /// <summary>When true (default) the wheel zooms toward the cursor; when false it falls through to normal wheel-scroll.</summary>
    public bool ZoomWithWheel { get => GetValue<bool>(ZoomWithWheelProperty); set => SetValue(ZoomWithWheelProperty, value); }

    /// <summary>Current horizontal pan offset (content-space). Bindable two-way; also driven by drag/wheel.</summary>
    public double OffsetX { get => GetValue<double>(OffsetXProperty); set => SetValue(OffsetXProperty, value); }

    /// <summary>Current vertical pan offset (content-space). Bindable two-way; also driven by drag/wheel.</summary>
    public double OffsetY { get => GetValue<double>(OffsetYProperty); set => SetValue(OffsetYProperty, value); }

    /// <summary>Which axes a content drag pans. Default <see cref="PanningMode.Both"/>.</summary>
    public PanningMode PanningMode { get => GetValue<PanningMode>(PanningModeProperty); set => SetValue(PanningModeProperty, value); }

    /// <summary>The zoom of both axes as one (1 = 100%): set, it zooms both as <see cref="ZoomTo"/> does, holding the
    /// middle of the view; it follows <see cref="ScaleX"/> however that changes. Bindable two-way - a percent field or
    /// a slider for a zoom that keeps the content's proportions.</summary>
    public double Zoom { get => GetValue<double>(ZoomProperty); set => SetValue(ZoomProperty, value); }

    /// <summary>Whether the content is shown whole, as large as the view lets it be, and stays so as the view or the
    /// content changes size; zooming any other way turns it off. Bindable two-way.</summary>
    public bool FitsContent { get => GetValue<bool>(FitsContentProperty); set => SetValue(FitsContentProperty, value); }

    /// <summary>Zooms in a <see cref="ZoomStep"/>, up to <see cref="MaxScale"/>.</summary>
    public AdamantiumCommand ZoomInCommand
    {
        get => GetValue<AdamantiumCommand>(ZoomInCommandProperty);
        private set => SetReadOnlyValue(ZoomInCommandProperty, value);
    }

    /// <summary>Zooms out a <see cref="ZoomStep"/>, down to <see cref="MinScale"/>.</summary>
    public AdamantiumCommand ZoomOutCommand
    {
        get => GetValue<AdamantiumCommand>(ZoomOutCommandProperty);
        private set => SetReadOnlyValue(ZoomOutCommandProperty, value);
    }

    /// <summary>Back to 100%.</summary>
    public AdamantiumCommand ResetZoomCommand
    {
        get => GetValue<AdamantiumCommand>(ResetZoomCommandProperty);
        private set => SetReadOnlyValue(ResetZoomCommandProperty, value);
    }

    /// <summary>Shows the content whole: turns <see cref="FitsContent"/> on.</summary>
    public AdamantiumCommand FitContentCommand
    {
        get => GetValue<AdamantiumCommand>(FitContentCommandProperty);
        private set => SetReadOnlyValue(FitContentCommandProperty, value);
    }

    /// <summary>The zoom as a place from 0 to 1 for a slider: <see cref="MinScale"/> to 100% over the first half, 100%
    /// to <see cref="MaxScale"/> over the second, each by ratio. Bindable two-way.</summary>
    public double ZoomPosition
    {
        get => GetValue<double>(ZoomPositionProperty);
        set => SetValue(ZoomPositionProperty, value);
    }

    static ZoomBox()
    {
        Gestures.IsManipulationEnabledProperty.OverrideMetadata(typeof(ZoomBox), new PropertyMetadata(true));
        // Content smaller than the view sits where these say - the top left corner unless set otherwise.
        HorizontalContentAlignmentProperty.OverrideMetadata(typeof(ZoomBox),
            new PropertyMetadata(HorizontalAlignment.Left, PropertyMetadataOptions.AffectsArrange));
        VerticalContentAlignmentProperty.OverrideMetadata(typeof(ZoomBox),
            new PropertyMetadata(VerticalAlignment.Top, PropertyMetadataOptions.AffectsArrange));
        FocusableProperty.OverrideMetadata(typeof(ZoomBox), new PropertyMetadata(true));
        Bind(ZoomCommands.ZoomIn, static box => box.ZoomInCommand);
        Bind(ZoomCommands.ZoomOut, static box => box.ZoomOutCommand);
        Bind(ZoomCommands.ResetZoom, static box => box.ResetZoomCommand);
        Bind(ZoomCommands.FitContent, static box => box.FitContentCommand);
    }

    private static void Bind(RoutedCommand command, Func<ZoomBox, AdamantiumCommand> step) =>
        CommandManager.RegisterClassCommandBinding(typeof(ZoomBox), new CommandBinding(command,
            (sender, _) => step((ZoomBox)sender).Execute(null),
            (sender, e) => e.CanExecute = step((ZoomBox)sender).CanExecute(null)));

    public ZoomBox()
    {
        _zoom = new EasedValue(this, () => Math.Log(Math.Clamp(ScaleX, MinScale, MaxScale)), ApplyZoomLevel);
        ZoomInCommand = new AdamantiumCommand(() => ZoomTo(ScaleX * ZoomStep), () => ScaleX < MaxScale);
        ZoomOutCommand = new AdamantiumCommand(() => ZoomTo(ScaleX / ZoomStep), () => ScaleX > MinScale);
        ResetZoomCommand = new AdamantiumCommand(() =>
        {
            SetCurrentValue(FitsContentProperty, false);
            ZoomTo(1);
        });
        FitContentCommand = new AdamantiumCommand(() => SetCurrentValue(FitsContentProperty, true));
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        PreviewPointerWheelChanged += OnWheel;
        AddHandler(Gestures.ManipulationEvent, new ManipulationEventHandler(OnManipulation));

        _scroll = GetTemplateChild("PART_Scroll") as ScrollViewer;
        _surface = GetTemplateChild("PART_Surface") as ContentPresenter;

        if (_surface != null) _surface.LayoutTransform = _scale;
        if (_scroll != null)
        {
            _scroll.PanningMode = PanningMode;
            _scroll.ScrollChanged += OnScrollChanged;
        }
        ApplyScale();
    }

    public override void OnRemoveTemplate()
    {
        base.OnRemoveTemplate();
        PreviewPointerWheelChanged -= OnWheel;
        RemoveHandler(Gestures.ManipulationEvent, new ManipulationEventHandler(OnManipulation));
        if (_scroll != null) _scroll.ScrollChanged -= OnScrollChanged;
    }

    /// <summary>With the focus on the box itself the arrows move the view over content larger than it.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _scroll == null || !ReferenceEquals(e.OriginalSource, this) ||
            MarkerKeys.StepOf(e) is not { } step)
        {
            return;
        }

        var before = _scroll.ScrollOffset;
        _scroll.SetScrollOffset(before + step * KeyScroll);
        e.Handled = _scroll.ScrollOffset != before;
    }

    private void OnManipulation(object sender, ManipulationEventArgs e)
    {
        if (!ReferenceEquals(e.Source, this) || _scroll == null || _surface == null || e.State != ManipulationState.Delta) return;
        e.Handled = true;

        _zoom.Stop();
        var anchor = this.TranslatePoint(e.Origin - e.Translation, _scroll);
        var next = Math.Clamp(ScaleX * e.Scale, MinScale, MaxScale);
        // From where the content is SHOWN, a rubber band's stretch included, so the pinch does not jump it by that much.
        var shown = _scroll.ScrollOffset + _scroll.OverscrollOffset;
        var target = ((_pendingOffset ?? shown) + anchor) * (float)(next / ScaleX) - anchor - e.Translation;
        if (next == ScaleX)
        {
            if (_pendingOffset != null)
            {
                _pendingOffset = target;
            }
            else
            {
                _scroll.SetScrollOffset(target);
            }

            return;
        }

        _pendingOffset = target;
        SetCurrentValue(ScaleXProperty, next);
        SetCurrentValue(ScaleYProperty, next);
    }

    // A zoom other than the fit's turns the fit off.
    private static void OnScaleChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not ZoomBox box)
        {
            return;
        }

        if (!box._fitting && box.FitsContent)
        {
            box.SetCurrentValue(FitsContentProperty, false);
        }

        box.ApplyScale();
        box.FollowScale();
        box.ZoomInCommand.RaiseCanExecuteChanged();
        box.ZoomOutCommand.RaiseCanExecuteChanged();
    }

    private static void OnZoomPositionChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not ZoomBox { _followingScale: false } box || e.NewValue is not double position)
        {
            return;
        }

        if (double.IsFinite(position))
        {
            box.ZoomTo(box.ZoomAt(position));
        }

        box.FollowScale();
    }

    private static void OnZoomChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not ZoomBox { _followingScale: false } box || e.NewValue is not double zoom)
        {
            return;
        }

        if (double.IsFinite(zoom))
        {
            box.ZoomTo(zoom);
        }

        // A zoom past the limits, or one the scale already was, leaves the scale where it is: so does Zoom.
        box.FollowScale();
    }

    // Zoom and the slider's place take up the scale as it is, without asking for a zoom of their own.
    private void FollowScale()
    {
        _followingScale = true;
        SetCurrentValue(ZoomProperty, ScaleX);
        SetCurrentValue(ZoomPositionProperty, PositionOf(ScaleX));
        _followingScale = false;
    }

    // MinScale to 100% over the left half and 100% to MaxScale over the right, each by ratio: every step zooms by the
    // same factor on its side, and 100% stands in the middle. Limits that leave 100% out are spread over the whole way.
    private double PositionOf(double zoom)
    {
        var least = MinScale;
        var most = MaxScale;
        zoom = Math.Clamp(zoom, least, most);
        if (least >= 1 || most <= 1)
        {
            return Math.Log(zoom / least) / Math.Log(most / least);
        }

        return zoom <= 1
            ? Math.Log(zoom / least) / Math.Log(1 / least) / 2
            : 0.5 + Math.Log(zoom) / Math.Log(most) / 2;
    }

    private double ZoomAt(double position)
    {
        var least = MinScale;
        var most = MaxScale;
        position = Math.Clamp(position, 0, 1);
        if (least >= 1 || most <= 1)
        {
            return least * Math.Pow(most / least, position);
        }

        var zoom = position <= 0.5
            ? least * Math.Pow(1 / least, position * 2)
            : Math.Pow(most, (position - 0.5) * 2);
        return Math.Round(zoom, 2);
    }

    private static void OnScaleLimitChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is ZoomBox box)
        {
            box.ZoomInCommand.RaiseCanExecuteChanged();
            box.ZoomOutCommand.RaiseCanExecuteChanged();
            box.FollowScale();
            box.InvalidateMeasure();
        }
    }

    private static void OnFitsContentChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e) =>
        (d as ZoomBox)?.InvalidateMeasure();

    // The fit is worked out before the content is laid out in the scale it gives, not from the scroll viewer's report
    // in the middle of its own layout; and again in the view the scroll viewer is left with once arranged, which a
    // theme's frame round it or a smaller final room can make less than the room the box was measured in.
    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        var room = RoomInside(availableSize);
        Fit(new Size<double>(room.Width - _frameAroundView.Width, room.Height - _frameAroundView.Height));
        return base.MeasureOverride(availableSize);
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        var arranged = base.ArrangeOverride(finalSize);
        if (_scroll != null)
        {
            var room = RoomInside(finalSize);
            var view = _scroll.ViewportSize;
            _frameAroundView = new Size<double>(Math.Max(0, room.Width - view.Width), Math.Max(0, room.Height - view.Height));
            Fit(view);
        }

        return arranged;
    }

    private Size<double> RoomInside(Size<double> size) => new(
        size.Width - Padding.Left - Padding.Right - BorderThickness.Left - BorderThickness.Right,
        size.Height - Padding.Top - Padding.Bottom - BorderThickness.Top - BorderThickness.Bottom);

    // While FitsContent says so: the scale that shows the content whole in the room the box has, from the content's own
    // size. The view scrolls back by itself, as the content is no larger than it then.
    private void Fit(Size<double> room)
    {
        // What is shown: the content itself, or what its template made of it.
        var shown = Content as IMeasurableComponent ?? _surface?.VisualChildren.FirstOrDefault() as IMeasurableComponent;
        if (!FitsContent || shown is not { } content || !double.IsFinite(room.Width) || !double.IsFinite(room.Height) ||
            room.Width <= 0 || room.Height <= 0)
        {
            return;
        }

        content.Measure(new Size<double>(double.PositiveInfinity, double.PositiveInfinity));
        var own = content.DesiredSize;
        if (own.Width <= 0 || own.Height <= 0)
        {
            return;
        }

        var fit = Math.Clamp(Math.Min(room.Width / own.Width, room.Height / own.Height), MinScale, MaxScale);
        // A change this small would only bring the same fit back on the next measure.
        if (Math.Abs(fit - ScaleX) <= ScaleX * 1e-4 && Math.Abs(fit - ScaleY) <= ScaleY * 1e-4)
        {
            return;
        }

        _zoom.Stop();
        _pendingOffset = null;
        _fitting = true;
        SetCurrentValue(ScaleXProperty, fit);
        SetCurrentValue(ScaleYProperty, fit);
        _fitting = false;
    }

    // Mirror ScaleX/ScaleY onto the surface's LayoutTransform; being a layout transform, this re-measures the surface and
    // grows (or shrinks) the scrollable extent.
    private void ApplyScale()
    {
        _scale.ScaleX = ScaleX;
        _scale.ScaleY = ScaleY;
    }

    private static void OnPanningModeChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is ZoomBox z && z._scroll != null) z._scroll.PanningMode = z.PanningMode;
    }

    private static void OnOffsetChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not ZoomBox z || z._scroll == null || z._syncingOffset) return;
        z._scroll.SetScrollOffset(new Vector2<double>((float)z.OffsetX, (float)z.OffsetY));
    }

    private void OnWheel(object sender, PointerWheelEventArgs e)
    {
        if (!ZoomWithWheel || _scroll == null || _surface == null) return;
        e.Handled = true; // consumed as zoom, not scroll

        _zoomAnchorViewport = e.GetPosition(_scroll);
        _zoomAnchorContent = (_scroll.ScrollOffset + _zoomAnchorViewport - SurfaceOrigin()) * (float)(1.0 / ScaleX);

        _zoom.Rate = ZoomSmoothRate;
        _zoom.EaseBy(Math.Log(ZoomStep) * e.Delta / 120.0, Math.Log(MinScale), Math.Log(MaxScale));
    }

    // Where content smaller than the view stands in it, by the content alignment; a scrolled axis starts at 0.
    private Vector2<double> SurfaceOrigin()
    {
        var spareX = Math.Max(0, _scroll.ViewportSize.Width - _scroll.ExtentSize.Width);
        var spareY = Math.Max(0, _scroll.ViewportSize.Height - _scroll.ExtentSize.Height);
        var x = HorizontalContentAlignment switch
        {
            HorizontalAlignment.Center => spareX / 2,
            HorizontalAlignment.Right => spareX,
            _ => 0
        };
        var y = VerticalContentAlignment switch
        {
            VerticalAlignment.Center => spareY / 2,
            VerticalAlignment.Bottom => spareY,
            _ => 0
        };
        return new Vector2<double>(x, y);
    }

    private void ApplyZoomLevel(double level)
    {
        if (_scroll == null || _surface == null)
        {
            _zoom.Stop();
            return;
        }

        var next = Math.Clamp(Math.Exp(level), MinScale, MaxScale);
        _pendingOffset = _zoomAnchorContent * (float)next - _zoomAnchorViewport;
        SetCurrentValue(ScaleXProperty, next);
        SetCurrentValue(ScaleYProperty, next);
    }

    private void OnScrollChanged(object sender, EventArgs e)
    {
        // A scale change grew the extent and raised this; the clamp now uses the NEW extent, so the zoom-to-cursor target
        // lands correctly (applying it in the wheel handler would clamp against the OLD, smaller extent).
        if (_pendingOffset is { } target)
        {
            _pendingOffset = null;
            _scroll.SetScrollOffset(target);
            return;   // that set re-raises ScrollChanged; the offset sync runs then
        }

        // The view or the content took another size: the fit follows, in the box's next measure.
        if (FitsContent)
        {
            InvalidateMeasure();
        }

        _syncingOffset = true;
        var off = _scroll.ScrollOffset;
        SetCurrentValue(OffsetXProperty, (double)off.X);
        SetCurrentValue(OffsetYProperty, (double)off.Y);
        _syncingOffset = false;
    }

    /// <summary>Zooms both axes to <paramref name="scale"/>, clamped between <see cref="MinScale"/> and
    /// <see cref="MaxScale"/>, holding the middle of the view where it is.</summary>
    public void ZoomTo(double scale)
    {
        var next = Math.Clamp(scale, MinScale, MaxScale);
        _zoom.Stop();
        if (next == ScaleX && next == ScaleY)
        {
            return;
        }

        if (_scroll != null && next != ScaleX)
        {
            var middle = new Vector2<double>((float)(_scroll.ViewportSize.Width / 2), (float)(_scroll.ViewportSize.Height / 2));
            _pendingOffset = (_scroll.ScrollOffset + middle - SurfaceOrigin()) * (float)(next / ScaleX) - middle;
        }

        SetCurrentValue(ScaleXProperty, next);
        SetCurrentValue(ScaleYProperty, next);
    }

    /// <summary>Moves what the box shows by <paramref name="dx"/>, <paramref name="dy"/> of its own units, as a drag that
    /// far would: the content follows on the axes <see cref="PanningMode"/> lets a drag pan, stopping at its edges.
    /// </summary>
    public void PanBy(double dx, double dy)
    {
        if (_scroll == null)
        {
            return;
        }

        var by = new Vector2<double>(
            PanningMode is PanningMode.Both or PanningMode.HorizontalOnly ? dx : 0,
            PanningMode is PanningMode.Both or PanningMode.VerticalOnly ? dy : 0);
        _zoom.Stop();
        // A zoom still waiting for its extent takes the pan into its target, as a pinch does.
        if (_pendingOffset is { } pending)
        {
            _pendingOffset = pending - by;
            return;
        }

        // From where the content is shown, a rubber band's stretch included.
        _scroll.SetScrollOffset(_scroll.ScrollOffset + _scroll.OverscrollOffset - by);
    }

    internal ScrollViewer ScrollPart => _scroll;

    protected override AutomationPeer OnCreateAutomationPeer() => new ZoomBoxAutomationPeer(this);

    /// <summary>Resets zoom to 100% and scroll to the origin.</summary>
    public void Reset()
    {
        _zoom.Stop();
        _pendingOffset = null;
        SetCurrentValue(ScaleXProperty, 1.0);
        SetCurrentValue(ScaleYProperty, 1.0);
        _scroll?.SetScrollOffset(default);
    }
}
