using System;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>The hover tooltips of one popup host - a window, a plate: one card at a time, shown in the host's popup
/// layer after the element's delay, and the element it waits for. A host is one context's, on one thread.</summary>
internal sealed class ToolTips
{
    private const double CardGap = 4;
    private const double UnderPointer = 20;

    // Built on the first show, so nothing is made for a host whose elements never show a tip.
    private Popup _popup;
    private ToolTip _toolTip;
    private DispatcherTimer _timer;
    private IInputComponent _pending;   // element awaiting show, or the one currently shown
    private bool _inRegion;
    private object _regionTip;
    private Rect _region;
    private IInputComponent _regionsUnder;
    private Vector2<double> _regionsPoint;
    // Where the pointer rests on the element whose tip waits - for a tip placed at the pointer.
    private Vector2<double> _pointerPoint;
    private IInputComponent _quietOwner;
    private Rect _quietRegion;
    // The discards of the host's context, followed while an element is held here.
    private DiscardQueue _discards;

    private readonly PointerEventHandler _movedOver;
    private readonly EventHandler<AdamantiumPropertyChangedEventArgs> _pendingChanged;
    private readonly PointerEventHandler _exited;
    private readonly DiscardedVisuals.DiscardedHandler _discarded;
    private readonly EventHandler<VisualTreeAttachmentEventArgs> _detached;

    public ToolTips()
    {
        _movedOver = OnPointerMovedOver;
        _pendingChanged = OnPendingChanged;
        _exited = OnPointerExited;
        _discarded = OnDiscarded;
        _detached = OnDetached;
    }

    /// <summary>The pointer entered an element with a tip of its own: its card waits for the element's delay.</summary>
    public void Enter(IInputComponent input, PointerEventArgs e)
    {
        if (_inRegion) Hide();
        Pend(input);
        _inRegion = false;
        _pointerPoint = e.GetPosition(input);
        Arm(input);
    }

    /// <summary>The pointer moved on an element with parts: the card of the part under it, or none.</summary>
    public void MoveOnRegions(IInputComponent input, PointerEventArgs e, bool held, bool onTipOfItsOwn)
    {
        if (held || onTipOfItsOwn)
        {
            if (held)
            {
                Hold(ref _regionsUnder, null);
            }
            else
            {
                LetRegionsGo(input);
            }

            if (ReferenceEquals(_pending, input))
            {
                Hide();
            }
            return;
        }

        AskRegions(input, e.GetPosition(input));
    }

    /// <summary>The pointer left an element with parts, or its parts were taken away: its card goes.</summary>
    public void LeaveRegions(IInputComponent input)
    {
        LetRegionsGo(input);
        if (ReferenceEquals(_pending, input))
        {
            Hide();
        }
    }

    /// <summary>Asks the parts of <paramref name="input"/> again where the still pointer rests on it.</summary>
    public void RefreshRegions(IInputComponent input)
    {
        if (ReferenceEquals(input, _regionsUnder) && input.IsPointerOver)
        {
            AskRegions(input, _regionsPoint);
        }
    }

    /// <summary>A press on <paramref name="pressed"/>: the card of the element it is in or on goes, until the next hover.
    /// </summary>
    public void Press(IUIComponent pressed)
    {
        if (_pending is not IUIComponent owner || (!IsWithin(pressed, owner) && !IsWithin(owner, pressed))) return;

        if (_inRegion)
        {
            Hold(ref _quietOwner, _pending);
            _quietRegion = _region;
        }

        Hide();
    }

    /// <summary>A menu or a list dropped open in the host takes the card of anything outside it away.</summary>
    public void FlyoutOpened()
    {
        if (_pending is IUIComponent owner && Popup.IsBeneathOpenFlyout(owner)) Hide();
    }

    private void LetRegionsGo(IInputComponent input)
    {
        if (ReferenceEquals(_regionsUnder, input))
        {
            Hold(ref _regionsUnder, null);
        }

        if (ReferenceEquals(_quietOwner, input))
        {
            Hold(ref _quietOwner, null);
        }
    }

    private void AskRegions(IInputComponent input, Vector2<double> point)
    {
        Hold(ref _regionsUnder, input);
        _regionsPoint = point;
        if (input.GetValue(ToolTipService.ToolTipRegionsProperty) is not IToolTipRegions regions ||
            !regions.TryGetToolTipAt(point, out var tip, out var region) ||
            (tip is not IUIComponent && string.IsNullOrEmpty(tip?.ToString())))
        {
            Hold(ref _quietOwner, null);
            if (ReferenceEquals(_pending, input))
            {
                Hide();
            }

            return;
        }

        if (ReferenceEquals(_quietOwner, input) && region == _quietRegion)
        {
            return;
        }

        Hold(ref _quietOwner, null);
        if (ReferenceEquals(_pending, input) && _inRegion && region == _region && Equals(tip, _regionTip))
        {
            return;
        }

        if (_pending != null)
        {
            Hide();
        }

        Pend(input);
        _inRegion = true;
        _region = region;
        _regionTip = tip;
        Arm(input);
    }

    // THE WAIT BEFORE A CARD, ticking on the loop of the element the card is for.
    private void Arm(IInputComponent input)
    {
        Disarm();
        _timer = new DispatcherTimer(input);
        _timer.Tick += OnTimerTick;
        _timer.Start(TimeSpan.FromMilliseconds((double)input.GetValue(ToolTipService.InitialShowDelayProperty)));
    }

    // Stopped and let go, so the element it was waiting for is not held by it.
    private void Disarm()
    {
        if (_timer == null) return;

        _timer.Stop();
        _timer.Tick -= OnTimerTick;
        _timer.Dispose();
        _timer = null;
    }

    // The element whose tip waits or shows - the one element watched: where the pointer rests on it, the pointer leaving
    // it, and its tip cleared, which takes the card down.
    private void Pend(IInputComponent input)
    {
        if (ReferenceEquals(_pending, input)) return;

        if (_pending != null)
        {
            _pending.PropertyChanged -= _pendingChanged;
            _pending.PointerExited -= _exited;
            _pending.RemoveHandler(PointerEvents.PointerMovedEvent, _movedOver);
        }

        Hold(ref _pending, input);
        if (input != null)
        {
            input.PropertyChanged += _pendingChanged;
            input.PointerExited += _exited;
            input.AddHandler(PointerEvents.PointerMovedEvent, _movedOver, handledEventsToo: true);
        }
    }

    private void OnPendingChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property == ToolTipService.ToolTipProperty && e.NewValue == null && ReferenceEquals(sender, _pending)) Hide();
    }

    // Until its card shows, the point the pointer rests on: a card placed at the pointer opens there, and stays.
    private void OnPointerMovedOver(object sender, PointerEventArgs e)
    {
        if (ReferenceEquals(sender, _pending) && !_inRegion && _popup is not { IsOpen: true })
        {
            _pointerPoint = e.GetPosition((IInputComponent)sender);
        }
    }

    private void OnPointerExited(object sender, PointerEventArgs e)
    {
        // Only once nothing is over the owner: one pointer leaving while another stays is not leaving it.
        if (ReferenceEquals(sender, _pending) && !_pending.IsPointerOver) Hide();
    }

    private static bool IsWithin(IUIComponent node, IUIComponent ancestor)
    {
        for (; node != null; node = node.VisualParent)
        {
            if (ReferenceEquals(node, ancestor)) return true;
        }

        return false;
    }

    private void OnTimerTick(object sender, EventArgs e)
    {
        Disarm();   // one-shot: fire once after the delay
        if (_pending is not { IsPointerOver: true }) return;   // pointer left during the delay

        Show(_pending);
    }

    private static double VerticalScaleOf(IInputComponent owner)
    {
        var world = owner.WorldTransform;
        var top = Vector3F.TransformCoordinate(new Vector3F(0, 0, 0), world);
        var bottom = Vector3F.TransformCoordinate(new Vector3F(0, 1, 0), world);
        var scale = Vector3F.Distance(top, bottom);
        return scale > 1e-6 ? scale : 1;
    }

    private void Show(IInputComponent owner)
    {
        // A tip that reads as nothing - a command with no label and no key - is no card at all.
        var regional = _inRegion && ReferenceEquals(owner, _pending);
        var tip = regional ? _regionTip : owner.GetValue(ToolTipService.ToolTipProperty);
        if ((tip is not IUIComponent && string.IsNullOrEmpty(tip?.ToString())) ||
            Popup.IsBeneathOpenFlyout(owner))
        {
            Hide();
            return;
        }

        Pend(owner);
        EnsureBuilt();

        // The themed ToolTip control renders both a string (via its template's ContentPresenter) and a UI element as-is.
        _toolTip.Content = tip;
        LimitWidth(owner, tip);

        // A part's tip and one placed at the pointer both stand just under the point the pointer rests on.
        var placementOfOwner = (PlacementMode)owner.GetValue(ToolTipService.PlacementProperty);
        var atPointer = regional || placementOfOwner == PlacementMode.Pointer;
        var point = regional ? _regionsPoint : _pointerPoint;
        var placement = atPointer ? PlacementMode.Relative : placementOfOwner;
        if (_popup.IsOpen && (_popup.Placement != placement || !ReferenceEquals(_popup.PlacementTarget, owner)))
        {
            _popup.IsOpen = false;
        }

        _popup.PlacementTarget = owner as UIComponent;
        _popup.HorizontalOffset = atPointer ? point.X : 0;
        _popup.VerticalOffset = atPointer ? point.Y + UnderPointer / VerticalScaleOf(owner) : CardGap;
        _popup.Placement = placement;
        _popup.DataContext = owner.DataContext;   // so bindings in a content tooltip resolve
        _popup.IsOpen = true;
    }

    private void LimitWidth(IInputComponent owner, object tip)
    {
        var maxWidth = (double)owner.GetValue(ToolTipService.MaxWidthProperty);
        var isInherited = owner.GetValueSource(ToolTipService.MaxWidthProperty) == ValuePriority.Inherited;
        if (!double.IsNaN(maxWidth) && !(isInherited && tip is IUIComponent))
        {
            _toolTip.MaxWidth = maxWidth;
        }
        else if (tip is IUIComponent)
        {
            _toolTip.MaxWidth = double.PositiveInfinity;
        }
        else
        {
            _toolTip.ClearValue(MeasurableUIComponent.MaxWidthProperty);
        }
    }

    // EMPTIED as well as closed: the card lives as long as its host, and what it last showed - the tip and the element
    // it was for - would live as long.
    private void Hide()
    {
        Disarm();
        Pend(null);
        _inRegion = false;
        _regionTip = null;
        _region = Rect.Empty;

        if (_popup != null)
        {
            _popup.IsOpen = false;
            _popup.PlacementTarget = null;
            _popup.DataContext = null;
            _toolTip.Content = null;

            // MEASURED to hand the tip back: a presenter lets its content go as it is measured, and a closed card never is.
            _toolTip.Measure(new Size<double>(0, 0), force: true);
        }
    }

    // Every element held here goes through this: while held, its leaving the tree and its context's discards let it go.
    private void Hold(ref IInputComponent field, IInputComponent element)
    {
        var before = field;
        field = element;
        if (before != null && !IsHeld(before))
        {
            before.DetachedFromVisualTreeEvent -= _detached;
        }

        if (element != null)
        {
            element.DetachedFromVisualTreeEvent -= _detached;
            element.DetachedFromVisualTreeEvent += _detached;
            if (_discards == null && element.UIContext is { } context)
            {
                _discards = context.Discards;
                _discards.Released += _discarded;
            }
        }
        else if (_discards != null && _pending == null && _regionsUnder == null && _quietOwner == null)
        {
            _discards.Released -= _discarded;
            _discards = null;
        }
    }

    private bool IsHeld(IInputComponent element) =>
        ReferenceEquals(element, _pending) || ReferenceEquals(element, _regionsUnder) || ReferenceEquals(element, _quietOwner);

    // An element taken out of the host's tree - moved to another window, removed - is let go: it is no longer this
    // host's, and its card, still waiting, would open in another host's layer.
    private void OnDetached(object sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is not IInputComponent element) return;

        LetRegionsGo(element);
        if (ReferenceEquals(_pending, element))
        {
            Hide();
        }
    }

    // An element thrown away while its tip is up takes the tip down: nothing else would, and the card would go on
    // showing what has been let go of.
    private void OnDiscarded(ReadOnlySpan<IFundamentalUIComponent> gone)
    {
        foreach (var component in gone)
        {
            if (ReferenceEquals(component, _regionsUnder) || ReferenceEquals(component, _quietOwner))
            {
                Hold(ref _regionsUnder, null);
                Hold(ref _quietOwner, null);
            }
        }

        if (_pending != null)
        {
            var tip = _toolTip?.Content;
            foreach (var component in gone)
            {
                if (ReferenceEquals(component, _pending) || (tip != null && ReferenceEquals(component, tip)))
                {
                    Hide();
                    return;
                }
            }
        }
    }

    private void EnsureBuilt()
    {
        if (_popup != null) return;

        // Not a target: shown next to the pointer and often under it, it would take the hover and the press away.
        _toolTip = new ToolTip { IsHitTestVisible = false };
        // Neither a press elsewhere nor Escape is the card's: it goes as the hover ends.
        _popup = new Popup { Child = _toolTip, VerticalOffset = CardGap, KeepOpen = true, DismissOnEscape = false };
    }
}
