using System;
using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>
/// The default physical <see cref="IScrollableContent"/>: it hosts a <see cref="ScrollViewer"/>'s content, measures
/// it unbounded on the scrollable axes (so it reports its full extent), and shows a window onto it by translating the
/// child by -<see cref="Offset"/> and clipping to the viewport (<see cref="UIComponent.ClipToBounds"/> -&gt; a
/// renderer scissor). A virtualizing panel can replace it later by implementing the same seam.
/// </summary>
public class ScrollContentPresenter : ContentPresenter, IScrollableContent
{
    // Pan (touch-style content drag): grab anywhere on the content and drag to scroll, no scrollbars needed. A small
    // threshold keeps a plain click on interactive content from being swallowed as a pan.
    private const double PanThreshold = 4;
    private bool _isPanning;
    private bool _panPressed;
    private MouseButtons _panButton = MouseButtons.Left;
    private Vector2<double> _panStartPoint;
    private Vector2<double> _panStartOffset;

    private Pointer _finger;
    private Vector2<double> _fingerStart;
    private Vector2<double> _fingerStartOffset;
    private bool _fingerScrolling;

    private Size<double> _extent;
    private Size<double> _viewport;
    private Vector2<double> _offset;
    private Vector2<double> _end;
    private readonly PanInertia _inertia;

    // How far past its end the content is shown, pulled there by a hand or run there by a flick: on top of the offset,
    // which itself stays inside the ends - the scroll bars and whatever binds the offset never see it.
    private Vector2<double> _stretch;
    private bool _rubberBand = true;
    private const double FarthestPastShare = 0.12;

    /// <summary>Flick velocity decay per second - higher stops a fling sooner (coasts less), lower glides further.</summary>
    public double InertiaFriction
    {
        get => _inertia.Friction;
        set => _inertia.Friction = value;
    }

    /// <summary>Wheel ease-to-target rate per second - higher is snappier, lower glides longer to the target.</summary>
    public double InertiaSmoothRate
    {
        get => _inertia.SmoothRate;
        set => _inertia.SmoothRate = value;
    }

    /// <summary>Speed (px/s) below which a flick is treated as stopped.</summary>
    public double MinFlickSpeed
    {
        get => _inertia.MinFlickSpeed;
        set => _inertia.MinFlickSpeed = value;
    }

    /// <summary>Release speed (px/s) needed to start a flick.</summary>
    public double FlickStartSpeed
    {
        get => _inertia.FlickStartSpeed;
        set => _inertia.FlickStartSpeed = value;
    }

    /// <summary>Enables inertial scrolling (smooth wheel + flick momentum). On by default; a ScrollViewer/theme can
    /// turn it off to get instant scrolling back.</summary>
    public bool IsInertiaEnabled { get; set; } = true;

    /// <summary>Whether a hand pulls the content past its end on a band and a flick runs out past it and turns back -
    /// see <see cref="ScrollViewer.IsRubberBandEnabled"/>.</summary>
    public bool IsRubberBandEnabled
    {
        get => _rubberBand;
        set
        {
            if (_rubberBand == value) return;

            _rubberBand = value;
            _inertia.Stop();
            _inertia.Edges = value ? Ends : null;
            LetGoOfStretch();
        }
    }

    // When CanContentScroll is on and the hosted content contains an IScrollableContent (a virtualizing panel), this
    // presenter delegates the scroll mechanism to it instead of physically translating: the panel realizes only the
    // visible window. WPF's CanContentScroll, on the clean IScrollableContent seam.
    private IScrollableContent _inner;

    /// <summary>Delegate scrolling to an inner virtualizing panel (item scrolling) instead of pixel-translating the content.</summary>
    public bool CanContentScroll { get; set; }

    private bool Delegating => CanContentScroll && _inner != null;

    private Size<double> _measuredSlot;
    private Size<double> _answered;
    private bool _measuring;

    public ScrollContentPresenter()
    {
        _inertia = new PanInertia(this, () => Shown, ShowAt) { Edges = Ends, FarthestPast = FarthestPast };

        // The whole point of the presenter: the overflowing content is scissored to this viewport (see the renderer's
        // per-unit clip, which intersects every ClipToBounds ancestor).
        ClipToBounds = true;
        // (Focusable=false comes from ContentPresenter's metadata override - a passive presenter is never a focus target.)

        // A finger is watched whatever took its press: one that began on a button still scrolls.
        AddHandler(PointerEvents.PointerPressedEvent, new PointerPressedEventHandler(OnFingerPressed), handledEventsToo: true);
        AddHandler(PointerEvents.PointerMovedEvent, new PointerEventHandler(OnFingerMoved), handledEventsToo: true);
        AddHandler(PointerEvents.PointerReleasedEvent, new PointerReleasedEventHandler(OnFingerReleased), handledEventsToo: true);
        AddHandler(PointerEvents.PointerCanceledEvent, new PointerEventHandler(OnFingerGone), handledEventsToo: true);
        AddHandler(PointerEvents.PointerCaptureLostEvent, new PointerEventHandler(OnPanCaptureLost));
    }

    /// <summary>This clip is a VIEWPORT, so it binds adorners too: a focus ring on a row scrolled half out of the list
    /// must be cut by the list, the way the row itself is. See <see cref="IUIComponent.ClipsAdorners"/> for why that is
    /// the exception rather than the rule.</summary>
    public override bool ClipsAdorners => true;

    public Size<double> Extent => Delegating ? _inner.Extent : _extent;

    public Size<double> Viewport => _viewport;

    public Vector2<double> Offset => Delegating ? _inner.Offset : _offset;

    // The offset our LAST arrange actually translated the content to (see IScrollableContent.RealizedOffset). When we
    // delegate to a virtualizing panel, that's the offset ITS window was realized for; a physical (non-delegating) content
    // arranges to _offset directly, so it's just _offset.
    public Vector2<double> RealizedOffset => Delegating ? _inner.RealizedOffset : _offset;

    protected internal override Vector2<double> ContentScrollOffset => RealizedOffset;

    public bool CanScrollHorizontally { get; set; } = true;

    public bool CanScrollVertically { get; set; } = true;

    public bool FollowsEnd { get; set; }

    /// <summary>Which axes a content drag pans (set by the <see cref="ScrollViewer"/>). None = drag does nothing.</summary>
    public PanningMode PanningMode { get; set; } = PanningMode.None;

    /// <summary>Whether a finger scrolls the content - see <see cref="ScrollViewer.IsTouchScrollEnabled"/>.</summary>
    public bool IsTouchScrollEnabled { get; set; } = true;

    /// <summary>Whether the middle mouse button drags the content - see
    /// <see cref="ScrollViewer.IsMiddleButtonPanEnabled"/>.</summary>
    public bool IsMiddleButtonPanEnabled { get; set; } = true;

    public event EventHandler ScrollMetricsChanged;

    public void SetOffset(Vector2<double> offset)
    {
        _inertia.Stop();
        LetGoOfStretch();
        SetOffsetCore(offset);
    }

    /// <summary>How far past its ends the content is shown on top of <see cref="Offset"/>; zero at rest.</summary>
    public Vector2<double> Stretch => _stretch;

    // Where the content is shown: the offset, and how far past an end it is stretched.
    private Vector2<double> Shown => Offset + _stretch;

    private Vector2<double> Ends(Vector2<double> shown) => ClampOffset(shown, Extent, Viewport);

    // How far past an end a flick may run: a share of the viewport along an axis with somewhere to go, none along one
    // without.
    private Vector2<double> FarthestPast() => new(
        Overflows(true) ? _viewport.Width * FarthestPastShare : 0,
        Overflows(false) ? _viewport.Height * FarthestPastShare : 0);

    private bool Overflows(bool across) => across
        ? CanScrollHorizontally && Extent.Width > _viewport.Width
        : CanScrollVertically && Extent.Height > _viewport.Height;

    // Shows the content at `shown` as it is, past an end too - what the inertia writes; it keeps it in itself.
    private void ShowAt(Vector2<double> shown)
    {
        var inside = Ends(shown);
        SetStretch(_rubberBand ? shown - inside : Vector2<double>.Zero);
        SetOffsetCore(inside);
    }

    // Where a hand put the content, ends ignored, as the band shows it: past an end pulled back the harder the further.
    private void ShowByHand(Vector2<double> wanted)
    {
        var inside = Ends(wanted);
        var past = wanted - inside;
        SetStretch(_rubberBand
            ? new Vector2<double>(Overflows(true) ? RubberBand.Stretch(past.X, _viewport.Width) : 0,
                Overflows(false) ? RubberBand.Stretch(past.Y, _viewport.Height) : 0)
            : Vector2<double>.Zero);
        SetOffsetCore(inside);
    }

    // Where a hand taking the content now holds it, ends ignored: a stretch is taken where it is shown.
    private Vector2<double> HandOffset() => Offset + new Vector2<double>(
        RubberBand.Unstretch(_stretch.X, _viewport.Width), RubberBand.Unstretch(_stretch.Y, _viewport.Height));

    private void SetStretch(Vector2<double> stretch)
    {
        if (stretch == _stretch) return;

        _stretch = stretch;
        InvalidateArrange();
    }

    // Let go past an end: back to it on the spring, or at once without inertia.
    private void SpringBack()
    {
        if (_stretch == Vector2<double>.Zero) return;

        if (IsInertiaEnabled) _inertia.Fling(Vector2<double>.Zero);
        else SetStretch(Vector2<double>.Zero);
    }

    private void LetGoOfStretch() => SetStretch(Vector2<double>.Zero);

    // The hand let go: a flick runs on - out past an end and back - and anything else springs back.
    private void LetGo(uint timestamp)
    {
        if (!(IsInertiaEnabled && _inertia.Release(timestamp))) SpringBack();
    }

    // The actual offset set, WITHOUT canceling inertia - used by the inertia ticker itself.
    private void SetOffsetCore(Vector2<double> offset)
    {
        if (Delegating)
        {
            _inner.SetOffset(offset);   // the panel clamps, re-windows (realizes/rebinds entering rows), raises metrics
            InvalidateArrange();        // ...and WE re-translate the panel by the new -offset (transform-only scroll)
            return;
        }

        var clamped = ClampOffset(offset, _extent, _viewport);
        if (clamped == _offset) return;
        _offset = clamped;
        InvalidateArrange();   // reposition the child; the metrics event is raised from the arrange
    }

    /// <summary>Smoothly scrolls by <paramref name="delta"/> (the wheel path): eases toward an accumulating target, so
    /// rapid notches add up instead of jumping. Instant set when inertia is off.</summary>
    public void AnimateScrollBy(Vector2<double> delta)
    {
        if (!IsInertiaEnabled)
        {
            SetOffset(Offset + delta);
            return;
        }
        _inertia.GlideTo(ClampOffset(_inertia.Target + delta, Extent, Viewport));
    }

    // --- Pan: drag the content itself to scroll (the no-scrollbars / touch path) ---

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        // A finger scrolls by its own rule (OnFingerPressed). The middle button drags along the axes with somewhere to
        // go, wherever the press lands; the left one only where PanningMode lets it, since it selects and clicks.
        var middle = e.ChangedButton == MouseButtons.Middle && IsMiddleButtonPanEnabled &&
                     Scrollable(Vector2<double>.One) != Vector2<double>.Zero;
        var left = e.ChangedButton == MouseButtons.Left && PanningMode != PanningMode.None;
        // ...and not one something inside already took for itself - a 3D view turning on its buttons, an inner area.
        var takenInside = e.Pointer.Captured != null && !ReferenceEquals(e.Pointer.Captured, this);
        var panning = _panPressed && ReferenceEquals(e.Pointer.Captured, this);
        if (e.Handled || takenInside || panning || e.Pointer.Type == PointerType.Touch || !(middle || left))
        {
            return;
        }

        _isPanning = false;
        _panPressed = true;
        _panButton = e.ChangedButton;
        _panStartPoint = e.GetPosition(this);

        // The middle button is only NOTED here: the drag decides, as a finger's does, which area takes it - the nearest
        // that can move the way it goes. Neither taken nor handled until then, so a click stays a click for everyone.
        if (middle) return;

        _inertia.Stop();
        _inertia.ResetTracking();
        _panStartOffset = HandOffset();
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_panPressed || ReferenceEquals(e.Pointer, _finger)) return;

        var middle = _panButton == MouseButtons.Middle;
        var taken = ReferenceEquals(e.Pointer.Captured, this);
        if (!taken && !(middle && !_isPanning && !e.Handled && e.Pointer.Captured == null))
        {
            return;
        }

        // A middle press whose release went elsewhere is over: a move with the button up starts nothing.
        if (middle && !taken && (e.Modifiers & InputModifiers.MiddleMouseButton) == 0)
        {
            _panPressed = false;
            return;
        }

        var raw = e.GetPosition(this) - _panStartPoint;
        if (!_isPanning)
        {
            // Hold off until the drag clears the threshold, so a plain click isn't consumed as a (zero) pan.
            if (Math.Abs(raw.X) < PanThreshold && Math.Abs(raw.Y) < PanThreshold) return;

            if (middle)
            {
                // The middle drag goes to the nearest area that can move the way it goes; this one cannot, so the
                // move goes on to the one around it.
                if (Scrollable(raw) == Vector2<double>.Zero)
                {
                    _panPressed = false;
                    return;
                }

                _inertia.Stop();
                _inertia.ResetTracking();
                _panStartOffset = HandOffset();
                e.Pointer.Capture(this);
            }

            _isPanning = true;
        }

        // Restrict to the allowed axis (the other stays put). Dragging the content one way reveals what's behind it,
        // i.e. the offset moves opposite the pointer.
        var delta = _panButton == MouseButtons.Middle
            ? Scrollable(raw)
            : PanningMode switch
            {
                PanningMode.HorizontalOnly => new Vector2<double>(raw.X, 0),
                PanningMode.VerticalOnly => new Vector2<double>(0, raw.Y),
                _ => raw
            };
        ShowByHand(_panStartOffset - delta);   // the hand drives it directly (Down already stopped inertia)
        _inertia.Track(e.Timestamp);
        e.Handled = true;
    }

    // --- A finger: scrolls along the axes that have somewhere to go, taking the finger from what it began on ---

    private void OnFingerPressed(object sender, PointerPressedEventArgs e)
    {
        // A second finger leaves the first one's scroll alone. A first finger whose lift went elsewhere - an outer scroll
        // area took it, or it lifted outside - is gone from the surface, and the new one replaces it.
        if (!IsTouchScrollEnabled || e.Pointer.Type != PointerType.Touch ||
            _finger != null && (UIContext?.Pointers.Pointers ?? []).Contains(_finger))
        {
            return;
        }

        _inertia.Stop();
        _inertia.ResetTracking();
        _finger = e.Pointer;
        _fingerStart = e.GetPosition(this);
        _fingerStartOffset = HandOffset();
        _fingerScrolling = false;
    }

    private void OnFingerMoved(object sender, PointerEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer, _finger))
        {
            return;
        }

        if (e.Pointer.IsInGesture)
        {
            _fingerStart = e.GetPosition(this);
            _fingerStartOffset = HandOffset();
            _inertia.ResetTracking();
            return;
        }

        if (!_fingerScrolling)
        {
            // What takes the finger's moves itself - a slider's thumb, a text selection, a carried row, a scroll area
            // inside this one that took it first - keeps the gesture; so does what a held finger holds.
            if (e.Handled || e.Pointer.IsHolding ||
                e.Pointer.Captured is ScrollContentPresenter inner && !ReferenceEquals(inner, this))
            {
                _finger = null;
                SpringBack();
                return;
            }

            if (!PlatformSettings.ExceedsDragThreshold(Scrollable(e.GetPosition(this) - _fingerStart), this))
            {
                return;
            }

            // Taken from what the finger began on: a button lets go of the press and is not clicked.
            _fingerScrolling = true;
            e.Pointer.Capture(this);
        }

        ShowByHand(_fingerStartOffset - Scrollable(e.GetPosition(this) - _fingerStart));
        _inertia.Track(e.Timestamp);
        e.Handled = true;
    }

    private void OnFingerReleased(object sender, PointerReleasedEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer, _finger))
        {
            return;
        }

        var scrolled = _fingerScrolling;
        _finger = null;
        _fingerScrolling = false;
        if (!scrolled)
        {
            SpringBack();
            return;
        }

        e.Handled = true;   // a scroll, not a tap
        if (ReferenceEquals(e.Pointer.Captured, this)) e.Pointer.Capture(null);
        LetGo(e.Timestamp);
    }

    private void OnFingerGone(object sender, PointerEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer, _finger)) return;

        _finger = null;
        _fingerScrolling = false;
        SpringBack();
    }

    /// <summary>Whether <paramref name="pointer"/> may carry <paramref name="element"/> - a dragged row, a tab - now. The
    /// mouse and a pen always may. A finger may once it holds, or where no scroll area around the element could scroll
    /// under it: until then, the finger's move is a scroll.</summary>
    internal static bool LetsFingerCarry(Pointer pointer, IUIComponent element)
    {
        if (pointer.Type != PointerType.Touch || pointer.IsHolding)
        {
            return true;
        }

        for (var at = element?.VisualParent; at != null; at = at.VisualParent)
        {
            if (at is ScrollContentPresenter { IsTouchScrollEnabled: true } presenter &&
                presenter.Scrollable(Vector2<double>.One) != Vector2<double>.Zero)
            {
                return false;
            }
        }

        return true;
    }

    // A drag along the axes this content can actually move on; the others stay put.
    private Vector2<double> Scrollable(Vector2<double> drag)
    {
        var extent = Extent;
        return new Vector2<double>(
            CanScrollHorizontally && extent.Width > _viewport.Width ? drag.X : 0,
            CanScrollVertically && extent.Height > _viewport.Height ? drag.Y : 0);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.ChangedButton != _panButton || ReferenceEquals(e.Pointer, _finger))
        {
            return;
        }

        // Only a press of this area's own; ended before the capture goes, so letting go of it is not read as taken away.
        if (!_panPressed) return;

        var panned = _isPanning;
        _isPanning = false;
        _panPressed = false;

        if (ReferenceEquals(e.Pointer.Captured, this))
        {
            e.Pointer.Capture(null);
        }

        if (panned)
        {
            e.Handled = true;   // it was a pan, not a click
            LetGo(e.Timestamp);
        }
        else
        {
            SpringBack();
        }
    }

    // The mouse's press taken away - by the system, a window over this one, an outer area - without its release: before
    // the pan began as well, since the press already stopped a spring-back where it stood.
    private void OnPanCaptureLost(object sender, PointerEventArgs e)
    {
        if (!ReferenceEquals(e.Source, this) || !_panPressed || ReferenceEquals(e.Pointer, _finger)) return;

        _panPressed = false;
        _isPanning = false;
        SpringBack();
    }

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        // The content stands at its own top, wherever it is scrolled to.
        (VisualChildren.FirstOrDefault() as MeasurableUIComponent)?.PlaceAt(0, double.NaN);
        if (CanContentScroll)
        {
            // Measure the content at the VIEWPORT (not unbounded) so an inner virtualizing panel realizes only what's
            // visible; then delegate the scroll surface to it. base (ContentPresenter) builds + measures the content.
            _measuring = true;
            try
            {
                base.MeasureOverride(availableSize);
            }
            finally
            {
                _measuring = false;
            }

            ResolveInner();
            if (_inner != null)
            {
                // An unbounded axis is the parent ASKING for our natural size (a Grid star row probes its child that way
                // before it resolves the row), not telling us the whole content is on screen. Taking it for a viewport
                // wipes the scroll range and zeroes the offset every pass - the list then refuses to scroll. The viewport
                // is what ARRANGE hands us; measure only answers with a desired size.
                if (!double.IsInfinity(availableSize.Width)) _viewport = new Size<double>(availableSize.Width, _viewport.Height);
                if (!double.IsInfinity(availableSize.Height)) _viewport = new Size<double>(_viewport.Width, availableSize.Height);
                RaiseMetricsChanged();
                // The content capped by the slot, as on the physical path below: a list shorter than its popup's
                // MaxHeight shrinks to its rows instead of padding out to the cap.
                _measuredSlot = availableSize;
                _answered = ContentInSlot(availableSize);
                return _answered;
            }
        }

        // Physical path: measure the content unbounded on every axis the viewer allows scrolling, so it reports its
        // natural extent; constrained on a disabled axis so it fits.
        var constraint = new Size<double>(
            CanScrollHorizontally ? double.PositiveInfinity : availableSize.Width,
            CanScrollVertically ? double.PositiveInfinity : availableSize.Height);

        var extent = base.MeasureOverride(constraint);
        if (extent != _extent)
        {
            _extent = extent;
            RaiseMetricsChanged();
        }

        // Desired size = the content, capped by the viewport (an unbounded axis reports the full extent). NOT the whole
        // viewport: a viewer measured content-to-fit but capped by MaxHeight (e.g. a DropDown popup) must shrink to its
        // content when it's shorter than the cap, not pad out to the cap. A viewer that should FILL a fixed slot still
        // does - its Stretch alignment fills at ARRANGE regardless of this (smaller) desired size.
        return new Size<double>(
            double.IsInfinity(availableSize.Width) ? extent.Width : Math.Min(extent.Width, availableSize.Width),
            double.IsInfinity(availableSize.Height) ? extent.Height : Math.Min(extent.Height, availableSize.Height));
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        _viewport = finalSize;

        if (Delegating)
        {
            // The virtualizing panel arranges at absolute slots: keep it viewport-sized and slide it by the offset, so a
            // scroll is one translation here.
            var followed = StayAtEnd(_inner.Offset);
            if (followed != _inner.Offset) _inner.SetOffset(followed);
            var offset = _inner.Offset;
            _lastTranslatedInnerOffset = offset;   // so OnInnerMetricsChanged only re-invalidates on a REAL offset change
            if (VisualChildren.FirstOrDefault() is IMeasurableComponent inner)
            {
                // The element WE translate (the ItemsPresenter hosting the virtualizing panel) is the render MOTION NODE:
                // its subtree's batched instances bake in ITS space + reference its transform-table slot, so this
                // per-scroll-frame arrange marks ONE node (a 64-byte matrix rewrite + replay) instead of the global
                // transform flag (which re-baked every instance in the window - the scroll full-walk).
                if (inner is UIComponent innerUi) innerUi.IsRenderMotionNode = true;
                inner.Arrange(new Rect(-offset.X - _stretch.X, -offset.Y - _stretch.Y, finalSize.Width, finalSize.Height));
            }
            RaiseMetricsChanged();
            return finalSize;
        }

        _offset = ClampOffset(StayAtEnd(_offset), _extent, finalSize);

        if (VisualChildren.FirstOrDefault() is IMeasurableComponent content)
        {
            // Arrange the child at its full extent (at least the viewport), shifted up/left by the offset; the
            // ClipToBounds scissor trims the overflow to the viewport.
            var width = Math.Max(_extent.Width, finalSize.Width);
            var height = Math.Max(_extent.Height, finalSize.Height);
            content.Arrange(new Rect(-_offset.X - _stretch.X, -_offset.Y - _stretch.Y, width, height));
        }

        RaiseMetricsChanged();
        return finalSize;
    }

    // Find the inner virtualizing panel (first IScrollableContent in the content subtree) and track its metrics.
    /// <summary>The panel scrolled for, as found at the last measure; null for none.</summary>
    internal IScrollableContent Inner => _inner;

    private void ResolveInner()
    {
        var found = FindInner(this);
        if (ReferenceEquals(found, _inner)) return;
        Follow(found);
    }

    private void Follow(IScrollableContent inner)
    {
        if (_inner != null)
        {
            _inner.ScrollMetricsChanged -= OnInnerMetricsChanged;
            if (_inner is IUIComponent left) left.DetachedFromVisualTreeEvent -= OnInnerDetached;
        }

        _inner = inner;
        if (_inner != null)
        {
            _inner.ScrollMetricsChanged += OnInnerMetricsChanged;
            if (_inner is IUIComponent followed) followed.DetachedFromVisualTreeEvent += OnInnerDetached;
        }
    }

    // The panel found left the content - its item's container went with a source replaced - while nothing measures this
    // presenter again soon, in a closed popup: let go of it at once, or it keeps what it showed, and through it the
    // items, alive. The next measure, which the content changing asks for anyway, finds the panel there is; asking for
    // one here would put a presenter going with that container into a closed popup's layout queue, kept there.
    private void OnInnerDetached(object sender, VisualTreeAttachmentEventArgs e)
    {
        if (ReferenceEquals(sender, _inner))
        {
            Follow(null);
        }
    }

    // Back with its content, as a page kept between visits is, and measured as it left: nothing would find the panel
    // again.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!CanContentScroll || _inner != null) return;

        ResolveInner();
        if (_inner == null) return;

        if (_inner.Offset != _lastTranslatedInnerOffset) InvalidateArrange();
        RaiseMetricsChanged();
    }

    private static IScrollableContent FindInner(IUIComponent root) => ScrollableContent.FindIn(root);

    private Vector2<double> _lastTranslatedInnerOffset;

    private void OnInnerMetricsChanged(object sender, EventArgs e)
    {
        // Re-translate after the panel re-clamps its offset, but only on a real change: this also fires from the panel's
        // own arrange and would loop.
        if (Delegating && (_inner.Offset != _lastTranslatedInnerOffset || FollowsEnd && End() != _end)) InvalidateArrange();
        if (Delegating && !_measuring && ContentInSlot(_measuredSlot) != _answered) InvalidateMeasure();
        RaiseMetricsChanged();
    }

    private Size<double> ContentInSlot(Size<double> slot) => new(
        double.IsInfinity(slot.Width) ? _inner.Extent.Width : Math.Min(_inner.Extent.Width, slot.Width),
        double.IsInfinity(slot.Height) ? _inner.Extent.Height : Math.Min(_inner.Extent.Height, slot.Height));

    private Vector2<double> End() =>
        ClampOffset(new Vector2<double>(double.MaxValue, double.MaxValue), Extent, _viewport);

    private Vector2<double> StayAtEnd(Vector2<double> offset)
    {
        var before = _end;
        _end = End();
        if (!FollowsEnd || _end == before) return offset;

        // Shown to the end it had, or on its way there, the content goes on to the end it has; taken back from it, it stays.
        var aim = _inertia.Target;
        var velocity = _inertia.Velocity;
        var left = CanScrollVertically
            ? IsLeft(aim.Y, velocity.Y, before.Y, _end.Y)
            : IsLeft(aim.X, velocity.X, before.X, _end.X);
        if (left) return offset;

        var followed = CanScrollVertically
            ? new Vector2<double>(offset.X, _end.Y)
            : new Vector2<double>(_end.X, offset.Y);
        if (_inertia.IsActive && velocity == Vector2<double>.Zero)
        {
            _inertia.GlideTo(followed);
            return offset;
        }

        _inertia.Stop();
        LetGoOfStretch();
        return followed;
    }

    private static bool IsLeft(double aim, double velocity, double before, double end) =>
        velocity < 0 || aim < Math.Min(before, end) - 1;

    private void RaiseMetricsChanged() => ScrollMetricsChanged?.Invoke(this, EventArgs.Empty);

    private static Vector2<double> ClampOffset(Vector2<double> offset, Size<double> extent, Size<double> viewport)
    {
        var maxX = Math.Max(0, extent.Width - viewport.Width);
        var maxY = Math.Max(0, extent.Height - viewport.Height);
        return new Vector2<double>(Math.Clamp(offset.X, 0, maxX), Math.Clamp(offset.Y, 0, maxY));
    }
}
