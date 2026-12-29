using System;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>Scrolls content larger than itself with scrollbars the theme lays over the content or beside it. Owns scroll
/// policy and drives an
/// <see cref="IScrollableContent"/> that owns the mechanism; bars work in pixels.</summary>
public class ScrollViewer : ContentControl, IScrollViewer
{
    // A wheel notch (120 units) scrolls this many lines; a line is this many device-independent pixels.
    private const double WheelLinesPerNotch = 3;
    private const double LineStep = 16;

    private ScrollContentPresenter _presenter;
    private ScrollBar _verticalBar;
    private ScrollBar _horizontalBar;
    private bool _syncingBars;   // guards the metrics->bars push from bouncing back through ValueChanged

    // ATTACHED (WPF-style): set ScrollViewer.HorizontalScrollBarVisibility on ANY element (e.g. a ListBox) and its templated
    // ScrollViewer picks it up via {TemplateBinding (ScrollViewer.HorizontalScrollBarVisibility)} - no per-control property.
    // Default Disabled(H)/Auto(V) matches the item hosts' hardcoded policy, so unset hosts behave exactly as before.
    public static readonly AdamantiumProperty HorizontalScrollBarVisibilityProperty = AdamantiumProperty.RegisterAttached(
        nameof(HorizontalScrollBarVisibility), typeof(ScrollBarVisibility), typeof(AdamantiumComponent),
        new PropertyMetadata(ScrollBarVisibility.Disabled, PropertyMetadataOptions.AffectsMeasure, OnScrollBarVisibilityChanged));

    public static readonly AdamantiumProperty VerticalScrollBarVisibilityProperty = AdamantiumProperty.RegisterAttached(
        nameof(VerticalScrollBarVisibility), typeof(ScrollBarVisibility), typeof(AdamantiumComponent),
        new PropertyMetadata(ScrollBarVisibility.Auto, PropertyMetadataOptions.AffectsMeasure, OnScrollBarVisibilityChanged));

    public static ScrollBarVisibility GetHorizontalScrollBarVisibility(AdamantiumComponent e) => e.GetValue<ScrollBarVisibility>(HorizontalScrollBarVisibilityProperty);
    public static void SetHorizontalScrollBarVisibility(AdamantiumComponent e, ScrollBarVisibility value) => e.SetValue(HorizontalScrollBarVisibilityProperty, value);

    public static ScrollBarVisibility GetVerticalScrollBarVisibility(AdamantiumComponent e) => e.GetValue<ScrollBarVisibility>(VerticalScrollBarVisibilityProperty);
    public static void SetVerticalScrollBarVisibility(AdamantiumComponent e, ScrollBarVisibility value) => e.SetValue(VerticalScrollBarVisibilityProperty, value);

    // Scroll chaining (attached, default ON): when the wheel reaches this viewer's edge in the scroll direction, DON'T
    // swallow the event - leave it unhandled so it bubbles to a parent ScrollViewer (nested lists hand off instead of
    // dead-ending under the cursor, the classic nested-scroll annoyance). Set False for the isolated WPF behavior.
    public static readonly AdamantiumProperty ScrollChainingProperty = AdamantiumProperty.RegisterAttached(
        "ScrollChaining", typeof(bool), typeof(AdamantiumComponent), new PropertyMetadata(true));

    public static bool GetScrollChaining(AdamantiumComponent e) => e.GetValue<bool>(ScrollChainingProperty);
    public static void SetScrollChaining(AdamantiumComponent e, bool value) => e.SetValue(ScrollChainingProperty, value);

    public static readonly AdamantiumProperty FollowsEndProperty = AdamantiumProperty.RegisterAttached(
        nameof(FollowsEnd), typeof(bool), typeof(AdamantiumComponent), new PropertyMetadata(false, OnFollowsEndChanged));

    public static bool GetFollowsEnd(AdamantiumComponent e) => e.GetValue<bool>(FollowsEndProperty);

    /// <summary>Has what is scrolled to its end stay there as it grows - a chat, a log - until it is scrolled back.</summary>
    public static void SetFollowsEnd(AdamantiumComponent e, bool value) => e.SetValue(FollowsEndProperty, value);

    // True while both bars show, so a theme can treat the corner where they cross; read-only, since it reports what the
    // metrics produced.
    public static readonly AdamantiumProperty IsScrollBarCornerOccupiedProperty =
        AdamantiumProperty.RegisterReadOnly(nameof(IsScrollBarCornerOccupied), typeof(bool), typeof(ScrollViewer),
            new PropertyMetadata(false));

    /// <summary>Both scrollbars are visible, so the square where they meet is covered by neither.</summary>
    public bool IsScrollBarCornerOccupied
    {
        get => GetValue<bool>(IsScrollBarCornerOccupiedProperty);
        private set => SetReadOnlyValue(IsScrollBarCornerOccupiedProperty, value);
    }

    // The visible window's size, for a template to bind to: content that fills the window down to a size of its own,
    // and scrolls below it. Read-only, since the layout produces it.
    public static readonly AdamantiumProperty ViewportWidthProperty =
        AdamantiumProperty.RegisterReadOnly(nameof(ViewportWidth), typeof(double), typeof(ScrollViewer),
            new PropertyMetadata(0.0));

    public static readonly AdamantiumProperty ViewportHeightProperty =
        AdamantiumProperty.RegisterReadOnly(nameof(ViewportHeight), typeof(double), typeof(ScrollViewer),
            new PropertyMetadata(0.0));

    /// <summary>The width of the visible window onto the content; zero before templating.</summary>
    public double ViewportWidth
    {
        get => GetValue<double>(ViewportWidthProperty);
        private set => SetReadOnlyValue(ViewportWidthProperty, value);
    }

    /// <summary>The height of the visible window onto the content; zero before templating.</summary>
    public double ViewportHeight
    {
        get => GetValue<double>(ViewportHeightProperty);
        private set => SetReadOnlyValue(ViewportHeightProperty, value);
    }

    // Changing bar visibility at runtime (e.g. a TextBox toggling wrap) must re-push the CanScroll flags onto the
    // presenter - Disabled means "don't scroll this axis" (measure the content to the viewport so it wraps/fits), any
    // other value means "scrollable". Without this the presenter stayed on the flags captured once in OnApplyTemplate.
    private static void OnScrollBarVisibilityChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not ScrollViewer sv || sv._presenter == null) return;
        sv._presenter.CanScrollHorizontally = sv.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled;
        sv._presenter.CanScrollVertically = sv.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled;
        sv.ApplyBarVisibility();
        sv._presenter.InvalidateMeasure();
    }

    public static readonly AdamantiumProperty PanningModeProperty = AdamantiumProperty.Register(
        nameof(PanningMode), typeof(PanningMode), typeof(ScrollViewer),
        new PropertyMetadata(PanningMode.None, OnPanningModeChanged));

    public static readonly AdamantiumProperty IsTouchScrollEnabledProperty = AdamantiumProperty.Register(
        nameof(IsTouchScrollEnabled), typeof(bool), typeof(ScrollViewer),
        new PropertyMetadata(true, OnIsTouchScrollEnabledChanged));

    public static readonly AdamantiumProperty IsMiddleButtonPanEnabledProperty = AdamantiumProperty.Register(
        nameof(IsMiddleButtonPanEnabled), typeof(bool), typeof(ScrollViewer),
        new PropertyMetadata(true, OnIsMiddleButtonPanEnabledChanged));

    public static readonly AdamantiumProperty CanContentScrollProperty = AdamantiumProperty.Register(
        nameof(CanContentScroll), typeof(bool), typeof(ScrollViewer),
        new PropertyMetadata(false, OnCanContentScrollChanged));

    // Per-control inertia tuning - flows to this control's ScrollContentPresenter (the feel is not hardcoded).
    public static readonly AdamantiumProperty IsInertiaEnabledProperty = AdamantiumProperty.Register(
        nameof(IsInertiaEnabled), typeof(bool), typeof(ScrollViewer),
        new PropertyMetadata(true, OnInertiaSettingChanged));

    public static readonly AdamantiumProperty InertiaFrictionProperty = AdamantiumProperty.Register(
        nameof(InertiaFriction), typeof(double), typeof(ScrollViewer),
        new PropertyMetadata(PanInertia.ListFriction, OnInertiaSettingChanged));

    public static readonly AdamantiumProperty InertiaSmoothRateProperty = AdamantiumProperty.Register(
        nameof(InertiaSmoothRate), typeof(double), typeof(ScrollViewer),
        new PropertyMetadata(14.0, OnInertiaSettingChanged));

    public static readonly AdamantiumProperty IsRubberBandEnabledProperty = AdamantiumProperty.Register(
        nameof(IsRubberBandEnabled), typeof(bool), typeof(ScrollViewer),
        new PropertyMetadata(true, OnInertiaSettingChanged));

    // A scroll viewer is a passive container - not a keyboard-focus target (matches WPF). Comes for free from the
    // Focusable=false default (see InputUIComponent). A specific scrollable region that needs arrow-key scrolling can
    // opt back in with Focusable="True" in its markup.
    public ScrollViewer()
    {
        PointerWheelChanged += OnWheel;
    }

    // How much of the viewport a page keeps: a page that moved the WHOLE height would leave the reader with no line in
    // common between the two screens, which is why every reader (and every browser) keeps a couple of lines.
    private const double PageOverlap = 2 * LineStep;

    private const double EdgeSlack = 0.5;

    private bool HasVerticalRange =>
        _presenter is { CanScrollVertically: true } p && p.Extent.Height > p.Viewport.Height + EdgeSlack;

    private bool HasHorizontalRange =>
        _presenter is { CanScrollHorizontally: true } p && p.Extent.Width > p.Viewport.Width + EdgeSlack;

    /// <summary>Whether it has anywhere to scroll, on an axis it may scroll - what makes a wheel over it its own, even
    /// at an end.</summary>
    internal bool HasRange => HasVerticalRange || HasHorizontalRange;

    /// <summary>Scrolls one viewport minus a little overlap; false at the end or with nothing to scroll, so an outer
    /// viewer can take the key. Called by the window, since a ScrollViewer is not focusable.</summary>
    public bool PageVertically(bool back)
    {
        if (!HasVerticalRange) return false;

        var extent = _presenter.Extent;
        var viewport = _presenter.Viewport;
        var max = extent.Height - viewport.Height;
        var offset = ScrollOffset;
        if (back ? offset.Y <= EdgeSlack : offset.Y >= max - EdgeSlack) return false;

        _presenter.AnimateScrollBy(new Vector2<double>(0, back ? -Math.Max(viewport.Height - PageOverlap, LineStep)
                                                      : Math.Max(viewport.Height - PageOverlap, LineStep)));
        return true;
    }

    /// <summary>Jumps to the very top or the very bottom of the content (Home / End). Same contract as
    /// <see cref="PageVertically"/>: false when there is nothing to scroll or it is already parked there, so the
    /// caller can leave the key for someone else.</summary>
    public bool ScrollToVerticalEdge(bool toStart)
    {
        if (!HasVerticalRange) return false;

        var extent = _presenter.Extent;
        var viewport = _presenter.Viewport;
        var max = extent.Height - viewport.Height;
        var offset = ScrollOffset;
        if (toStart ? offset.Y <= EdgeSlack : offset.Y >= max - EdgeSlack) return false;

        _presenter.AnimateScrollBy(new Vector2<double>(0, (toStart ? 0 : max) - offset.Y));
        return true;
    }

    /// <summary>Which axes a content drag pans (default <see cref="PanningMode.None"/> - scrollbars/wheel only). Opt in
    /// to touch-style panning per axis without it being forced on every ScrollViewer.</summary>
    public PanningMode PanningMode
    {
        get => GetValue<PanningMode>(PanningModeProperty);
        set => SetValue(PanningModeProperty, value);
    }

    private static void OnPanningModeChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is ScrollViewer sv && sv._presenter != null) sv._presenter.PanningMode = sv.PanningMode;
    }

    /// <summary>Whether a finger scrolls the content, along the axes that have somewhere to go, with a flick at the
    /// end. On by default: on a touch screen a finger is the only way to scroll there is. A press that a finger began on
    /// a button turns into scrolling once it moves past the drag threshold, and the button is not clicked; what takes
    /// the finger's moves itself - a slider's thumb, a text selection - keeps them. <see cref="PanningMode"/> is the
    /// mouse's.</summary>
    public bool IsTouchScrollEnabled
    {
        get => GetValue<bool>(IsTouchScrollEnabledProperty);
        set => SetValue(IsTouchScrollEnabledProperty, value);
    }

    private static void OnIsTouchScrollEnabledChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is ScrollViewer sv && sv._presenter != null) sv._presenter.IsTouchScrollEnabled = sv.IsTouchScrollEnabled;
    }

    /// <summary>Whether the middle mouse button, held, drags the content along the axes that have somewhere to go -
    /// wherever it is pressed, the left button keeping its clicks and selections. The nearest area that can scroll takes
    /// it. On by default; <see cref="PanningMode"/> is the left button's.</summary>
    public bool IsMiddleButtonPanEnabled
    {
        get => GetValue<bool>(IsMiddleButtonPanEnabledProperty);
        set => SetValue(IsMiddleButtonPanEnabledProperty, value);
    }

    private static void OnIsMiddleButtonPanEnabledChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is ScrollViewer sv && sv._presenter != null) sv._presenter.IsMiddleButtonPanEnabled = sv.IsMiddleButtonPanEnabled;
    }

    public bool FollowsEnd
    {
        get => GetValue<bool>(FollowsEndProperty);
        set => SetValue(FollowsEndProperty, value);
    }

    private static void OnFollowsEndChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is ScrollViewer sv && sv._presenter != null) sv._presenter.FollowsEnd = sv.FollowsEnd;
    }

    /// <summary>When true, scrolling is delegated to a virtualizing panel inside the content (item scrolling) rather
    /// than pixel-translating the whole content. Set by item controls whose panel virtualizes.</summary>
    public bool CanContentScroll
    {
        get => GetValue<bool>(CanContentScrollProperty);
        set => SetValue(CanContentScrollProperty, value);
    }

    private static void OnCanContentScrollChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is ScrollViewer sv && sv._presenter != null) sv._presenter.CanContentScroll = sv.CanContentScroll;
    }

    /// <summary>Enables inertial scrolling (smooth wheel + flick momentum) for this control. Default true.</summary>
    public bool IsInertiaEnabled
    {
        get => GetValue<bool>(IsInertiaEnabledProperty);
        set => SetValue(IsInertiaEnabledProperty, value);
    }

    /// <summary>Flick velocity decay per second - higher stops a fling sooner (coasts less). Default 2, as the
    /// lists of iOS.</summary>
    public double InertiaFriction
    {
        get => GetValue<double>(InertiaFrictionProperty);
        set => SetValue(InertiaFrictionProperty, value);
    }

    /// <summary>Wheel ease-to-target rate per second - higher is snappier, lower glides longer. Default 14.</summary>
    public double InertiaSmoothRate
    {
        get => GetValue<double>(InertiaSmoothRateProperty);
        set => SetValue(InertiaSmoothRateProperty, value);
    }

    /// <summary>Whether a hand - a finger, or the mouse with <see cref="PanningMode"/> - pulls the content a little past
    /// its end against a growing pull, and a flick runs out past it and turns back, springing back either way. Default
    /// true; the wheel and the scroll bars stop at the end regardless.</summary>
    public bool IsRubberBandEnabled
    {
        get => GetValue<bool>(IsRubberBandEnabledProperty);
        set => SetValue(IsRubberBandEnabledProperty, value);
    }

    private static void OnInertiaSettingChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is ScrollViewer sv) sv.PushInertiaSettings();
    }

    private void PushInertiaSettings()
    {
        if (_presenter == null) return;
        _presenter.IsInertiaEnabled = IsInertiaEnabled;
        _presenter.InertiaFriction = InertiaFriction;
        _presenter.InertiaSmoothRate = InertiaSmoothRate;
        _presenter.IsRubberBandEnabled = IsRubberBandEnabled;
    }

    /// <summary>When the horizontal bar appears (default <see cref="ScrollBarVisibility.Auto"/>).</summary>
    public ScrollBarVisibility HorizontalScrollBarVisibility
    {
        get => GetValue<ScrollBarVisibility>(HorizontalScrollBarVisibilityProperty);
        set => SetValue(HorizontalScrollBarVisibilityProperty, value);
    }

    /// <summary>When the vertical bar appears (default <see cref="ScrollBarVisibility.Auto"/>).</summary>
    public ScrollBarVisibility VerticalScrollBarVisibility
    {
        get => GetValue<ScrollBarVisibility>(VerticalScrollBarVisibilityProperty);
        set => SetValue(VerticalScrollBarVisibilityProperty, value);
    }

    /// <summary><c>PART_ScrollContentPresenter</c>.</summary>
    protected override ContentPresenter ContentHost => _presenter;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        DetachParts();   // a template swap re-runs this; drop the old wiring first

        _presenter = GetTemplateChild("PART_ScrollContentPresenter") as ScrollContentPresenter;
        _verticalBar = GetTemplateChild("PART_VerticalScrollBar") as ScrollBar;
        _horizontalBar = GetTemplateChild("PART_HorizontalScrollBar") as ScrollBar;

        if (_presenter != null)
        {
            _presenter.CanScrollHorizontally = HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled;
            _presenter.CanScrollVertically = VerticalScrollBarVisibility != ScrollBarVisibility.Disabled;
            _presenter.PanningMode = PanningMode;
            _presenter.IsTouchScrollEnabled = IsTouchScrollEnabled;
            _presenter.IsMiddleButtonPanEnabled = IsMiddleButtonPanEnabled;
            _presenter.CanContentScroll = CanContentScroll;
            _presenter.FollowsEnd = FollowsEnd;
            PushInertiaSettings();
            _presenter.ScrollMetricsChanged += OnScrollMetricsChanged;
        }
        if (_verticalBar != null)
        {
            _verticalBar.Orientation = Orientation.Vertical;
            _verticalBar.ValueChanged += OnBarValueChanged;
        }
        if (_horizontalBar != null)
        {
            _horizontalBar.Orientation = Orientation.Horizontal;
            _horizontalBar.ValueChanged += OnBarValueChanged;
        }

        ApplyBarVisibility();
    }

    /// <summary>Let the template's parts go when the template does - see ScrollBar.OnRemoveTemplate.</summary>
    public override void OnRemoveTemplate()
    {
        base.OnRemoveTemplate();
        DetachParts();
    }

    private void DetachParts()
    {
        if (_presenter != null) { _presenter.ScrollMetricsChanged -= OnScrollMetricsChanged; _presenter = null; }
        if (_verticalBar != null) { _verticalBar.ValueChanged -= OnBarValueChanged; _verticalBar = null; }
        if (_horizontalBar != null) { _horizontalBar.ValueChanged -= OnBarValueChanged; _horizontalBar = null; }
        ViewportWidth = 0;
        ViewportHeight = 0;
    }

    // Content metrics changed (resize, scroll): push them onto the bars (Maximum/ViewportSize/Value) and re-evaluate
    // Auto visibility. Guarded so setting Value here doesn't bounce back through OnBarValueChanged into the presenter.
    private Size<double> _lastPushedExtent = new(-1, -1);
    private Size<double> _lastPushedViewport;
    private Vector2<double> _lastPushedOffset;
    private Vector2<double> _lastPushedStretch;

    private void OnScrollMetricsChanged(object sender, EventArgs e)
    {
        if (_presenter == null) return;
        var extent = _presenter.Extent;
        var viewport = _presenter.Viewport;
        var offset = _presenter.Offset;
        var stretch = _presenter.Stretch;
        ViewportWidth = viewport.Width;
        ViewportHeight = viewport.Height;

        // Coalesce sub-pixel scroll: skip pushing to the bars until the thumb would visibly move or extent/viewport change.
        // A stretch moving is never skipped: what follows the content sideways must follow it past the end too.
        if (extent == _lastPushedExtent && viewport == _lastPushedViewport && stretch == _lastPushedStretch)
        {
            // "Visible" is 0.5 DEVICE pixels: the thumb travel is in logical px, so the imperceptibility floor scales
            // with the display's DPI (0.5 logical px is a coarser skip on a hi-DPI panel where it maps to more device px).
            var dpi = RootVisual?.Window?.DpiScale ?? new Vector2<double>(1, 1);
            var span = new Vector2<double>((float)Math.Max(1, extent.Width - viewport.Width), (float)Math.Max(1, extent.Height - viewport.Height));
            var thumbMoveX = Math.Abs(offset.X - _lastPushedOffset.X) * viewport.Width / span.X * dpi.X;
            var thumbMoveY = Math.Abs(offset.Y - _lastPushedOffset.Y) * viewport.Height / span.Y * dpi.Y;
            if (thumbMoveX < 0.5 && thumbMoveY < 0.5) return;
        }
        _lastPushedExtent = extent;
        _lastPushedViewport = viewport;
        _lastPushedOffset = offset;
        _lastPushedStretch = stretch;

        _syncingBars = true;
        if (_verticalBar != null)
        {
            _verticalBar.Minimum = 0;
            _verticalBar.Maximum = Math.Max(0, extent.Height - viewport.Height);
            _verticalBar.ViewportSize = viewport.Height;
            _verticalBar.LargeChange = viewport.Height;
            _verticalBar.SmallChange = LineStep;
            _verticalBar.Value = offset.Y;
        }
        if (_horizontalBar != null)
        {
            _horizontalBar.Minimum = 0;
            _horizontalBar.Maximum = Math.Max(0, extent.Width - viewport.Width);
            _horizontalBar.ViewportSize = viewport.Width;
            _horizontalBar.LargeChange = viewport.Width;
            _horizontalBar.SmallChange = LineStep;
            _horizontalBar.Value = offset.X;
        }
        ApplyBarVisibility();
        _syncingBars = false;
        ScrollChanged?.Invoke(this, EventArgs.Empty);
    }

    // A bar moved (thumb drag, page, line, wheel-synced): push both bars' values as the new offset.
    private void OnBarValueChanged(object sender, ValueChangedEventArgs e)
    {
        if (_syncingBars || _presenter == null) return;
        var x = _horizontalBar?.Value ?? _presenter.Offset.X;
        var y = _verticalBar?.Value ?? _presenter.Offset.Y;
        _presenter.SetOffset(new Vector2<double>(x, y));
    }

    /// <summary>Current scroll offset of the content (top-left of the viewport within the extent). Zero before templating.</summary>
    public Vector2<double> ScrollOffset => _presenter?.Offset ?? default;

    /// <summary>How far past its ends the content is shown on top of <see cref="ScrollOffset"/> - a hand's stretch or a
    /// flick's run-out on the rubber band; zero at rest. What a strip that moves with the content, a grid's header, adds
    /// to the offset. Its changes raise <see cref="ScrollChanged"/> too.</summary>
    public Vector2<double> OverscrollOffset => _presenter?.Stretch ?? default;

    /// <summary>Size of the visible window onto the content. Zero before templating.</summary>
    public Size<double> ViewportSize => _presenter?.Viewport ?? default;

    /// <summary>Total size of the (possibly scaled) content. Zero before templating.</summary>
    public Size<double> ExtentSize => _presenter?.Extent ?? default;

    /// <summary>Sets the absolute scroll offset (content-space top-left of the viewport), clamped to the current extent.
    /// No-op before templating.</summary>
    public void SetScrollOffset(Vector2<double> offset) => _presenter?.SetOffset(offset);

    /// <summary>Raised after the scroll metrics (offset / extent / viewport) actually changed - lets a host react once the
    /// extent reflects a new layout (e.g. a ZoomBox applying a zoom-to-cursor offset after a scale change grew it).</summary>
    public event EventHandler ScrollChanged;

    /// <summary>Scroll the minimum amount so <paramref name="rect"/> (in CONTENT coordinates) is fully inside the viewport
    /// - the caret-follow primitive for a TextBox hosting its surface here. One larger than the viewport that already
    /// fills it stays as it is. No-op until the presenter exists.</summary>
    public void BringIntoView(Rect rect)
    {
        if (_presenter == null) return;
        var off = _presenter.Offset;
        var vp = _presenter.Viewport;
        var shown = new Vector2<double>(
            ComputeOffset(rect.X, rect.Right, off.X, vp.Width), ComputeOffset(rect.Y, rect.Bottom, off.Y, vp.Height));
        if (shown != off) _presenter.SetOffset(shown);
    }

    // Filling the viewport, it cannot be shown any better: aligned to an edge, it would go to the other one next time.
    private static double ComputeOffset(double start, double end, double offset, double viewport)
    {
        var fillsViewport = start <= offset && end >= offset + viewport;
        if (fillsViewport)
        {
            return offset;
        }

        if (start < offset)
        {
            return start;
        }

        return end > offset + viewport ? end - viewport : offset;
    }

    /// <summary>Scroll so a descendant element becomes visible. Its bounds are projected from its own local space into the
    /// content space (via the world transforms) and handed to <see cref="BringIntoView(Rect)"/>. No-op if the element is
    /// not actually under this viewer's content, or before templating.</summary>
    public void BringDescendantIntoView(IUIComponent target)
    {
        if (_presenter == null || target == null) return;
        // target-local -> world -> content-presenter-local (== viewport space; the content is already shifted by -offset
        // there, so add the current offset back to land in content space, which is what BringIntoView compares against).
        var toContent = target.WorldTransform * Matrix4x4F.Invert(_presenter.WorldTransform);
        var size = target.RenderSize;
        var p0 = Vector3F.TransformCoordinate(new Vector3F(0f, 0f, 0f), toContent);
        var p1 = Vector3F.TransformCoordinate(new Vector3F((float)size.Width, (float)size.Height, 0f), toContent);
        // ...a rubber band's stretch included: the content is shown shifted by that too.
        var off = _presenter.Offset + _presenter.Stretch;
        BringIntoView(new Rect(
            Math.Min(p0.X, p1.X) + off.X, Math.Min(p0.Y, p1.Y) + off.Y,
            Math.Abs(p1.X - p0.X), Math.Abs(p1.Y - p0.Y)));
    }

    private void OnWheel(object sender, PointerWheelEventArgs e)
    {
        if (_presenter == null) return;
        var step = (e.Delta / 120.0) * WheelLinesPerNotch * LineStep;

        var extent = _presenter.Extent;
        var viewport = _presenter.Viewport;
        var offset = ScrollOffset;
        var canV = HasVerticalRange;
        var canH = HasHorizontalRange;

        // A HORIZONTAL (tilt) wheel scrolls X; a vertical wheel scrolls Y, or X when there's no vertical range (a
        // horizontally-scrolling list). `delta` is the signed move on the active axis, with current/max for edge testing.
        Vector2<double> by;
        double delta, current, max;
        if (e.IsHorizontal)
        {
            if (!canH) return;                         // horizontal wheel, nothing to scroll -> bubble
            delta = step;                              // tilt right (delta>0) -> scroll right (offset +)
            by = new Vector2<double>(delta, 0); current = offset.X; max = extent.Width - viewport.Width;
        }
        else if (canV)
        {
            delta = -step;                             // wheel up (delta>0) -> scroll toward the top (offset -)
            by = new Vector2<double>(0, delta); current = offset.Y; max = extent.Height - viewport.Height;
        }
        else if (canH)
        {
            delta = -step;                             // vertical wheel over a horizontally-scrolling list
            by = new Vector2<double>(delta, 0); current = offset.X; max = extent.Width - viewport.Width;
        }
        else return;   // nothing scrollable here -> leave the wheel unhandled so a parent ScrollViewer takes it

        // Scroll chaining: at the edge in the scroll direction, DON'T handle - let the event bubble to a parent ScrollViewer
        // so a nested list hands off instead of dead-ending under the cursor. Disabled -> classic (always swallow).
        if (GetScrollChaining(this))
        {
            var atEdge = delta > 0 ? current >= max - EdgeSlack : current <= EdgeSlack;
            if (atEdge) return;   // e.Handled stays false -> bubbles up
        }

        _presenter.AnimateScrollBy(by);   // smooth (eased) wheel; instant if inertia is off
        e.Handled = true;
    }

    /// <summary>Puts both bars at the visibility the CURRENT metrics call for. Every entry into the question comes here -
    /// a template being applied, the mode being set, new metrics arriving - because a bar's own default is
    /// <see cref="Visibility.Visible"/>, and a decision made only when metrics happen to arrive leaves an Auto bar
    /// standing over content it has nothing to scroll.</summary>
    private void ApplyBarVisibility()
    {
        var extent = _presenter?.Extent ?? default;
        var viewport = _presenter?.Viewport ?? default;

        if (_verticalBar != null)
            _verticalBar.Visibility = ComputeVisibility(VerticalScrollBarVisibility, extent.Height, viewport.Height);
        if (_horizontalBar != null)
            _horizontalBar.Visibility = ComputeVisibility(HorizontalScrollBarVisibility, extent.Width, viewport.Width);

        // A bar the template never supplied is not a bar that is showing: an absent part reads as false, so a viewer
        // with one bar (or none) never claims the corner.
        IsScrollBarCornerOccupied = _verticalBar is { Visibility: Visibility.Visible }
                                    && _horizontalBar is { Visibility: Visibility.Visible };
    }

    private static Visibility ComputeVisibility(ScrollBarVisibility mode, double extent, double viewport) => mode switch
    {
        ScrollBarVisibility.Visible => Visibility.Visible,
        ScrollBarVisibility.Auto => viewport > 0 && extent > viewport + EdgeSlack ? Visibility.Visible : Visibility.Collapsed,
        _ => Visibility.Collapsed   // Disabled, Hidden: no bar (Hidden still scrolls via wheel/programmatic)
    };

    protected override AutomationPeer OnCreateAutomationPeer() =>
        TemplatedParent == null ? new ScrollViewerAutomationPeer(this) : null;
}
