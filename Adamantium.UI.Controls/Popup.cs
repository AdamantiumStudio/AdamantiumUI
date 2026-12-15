using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>
/// Shows its <see cref="Child"/> on a window-wide overlay layer (NOT a separate OS window): it never leaves the parent
/// window's bounds. The child is positioned relative to <see cref="PlacementTarget"/> via <see cref="Placement"/> +
/// offsets, re-evaluated every frame, so it FOLLOWS a moving target (e.g. a value tooltip riding a slider thumb). The
/// popup occupies no space where it is declared - it is a portal into the window's <see cref="PopupLayer"/>.
/// </summary>
public class Popup : MeasurableUIComponent, IContainer
{
    static Popup()
    {
        FocusManager.IsFocusScopeProperty.OverrideMetadata(typeof(Popup), new PropertyMetadata(true));
        // An overlay element has no visual path back to its window; only the popup layer knows it. Set before the first
        // popup is made, so before any element is on an overlay.
        KeyboardNavigation.HostOf = element => HostOf(element);
    }

    public static readonly AdamantiumProperty IsOpenProperty = AdamantiumProperty.Register(nameof(IsOpen),
        typeof(bool), typeof(Popup), new PropertyMetadata(false, OnIsOpenChanged));

    public static readonly AdamantiumProperty ChildProperty = AdamantiumProperty.Register(nameof(Child),
        typeof(IMeasurableComponent), typeof(Popup), new PropertyMetadata(null, OnChildChanged));

    public static readonly AdamantiumProperty ChildTemplateProperty = AdamantiumProperty.Register(nameof(ChildTemplate),
        typeof(ControlTemplate), typeof(Popup), new PropertyMetadata(null));

    public static readonly AdamantiumProperty PlacementTargetProperty = AdamantiumProperty.Register(nameof(PlacementTarget),
        typeof(UIComponent), typeof(Popup), new PropertyMetadata(null));

    public static readonly AdamantiumProperty PlacementProperty = AdamantiumProperty.Register(nameof(Placement),
        typeof(PlacementMode), typeof(Popup), new PropertyMetadata(PlacementMode.Bottom));

    public static readonly AdamantiumProperty PlacementAlignmentProperty = AdamantiumProperty.Register(nameof(PlacementAlignment),
        typeof(PlacementAlignment), typeof(Popup), new PropertyMetadata(PlacementAlignment.Center));

    public static readonly AdamantiumProperty RelativeCornerProperty = AdamantiumProperty.Register(nameof(RelativeCorner),
        typeof(PlacementCorner), typeof(Popup), new PropertyMetadata(PlacementCorner.TopLeft));

    public static readonly AdamantiumProperty HorizontalOffsetProperty = AdamantiumProperty.Register(nameof(HorizontalOffset),
        typeof(double), typeof(Popup), new PropertyMetadata(0.0));

    public static readonly AdamantiumProperty VerticalOffsetProperty = AdamantiumProperty.Register(nameof(VerticalOffset),
        typeof(double), typeof(Popup), new PropertyMetadata(0.0));

    public static readonly AdamantiumProperty FlipToFitProperty = AdamantiumProperty.Register(nameof(FlipToFit),
        typeof(bool), typeof(Popup), new PropertyMetadata(false));

    public static readonly AdamantiumProperty StaysBesideTargetProperty = AdamantiumProperty.Register(nameof(StaysBesideTarget),
        typeof(bool), typeof(Popup), new PropertyMetadata(false));

    public static readonly AdamantiumProperty DockEdgeProperty = AdamantiumProperty.Register(nameof(DockEdge),
        typeof(Dock?), typeof(Popup), new PropertyMetadata(null));

    public static readonly AdamantiumProperty DockFillProperty = AdamantiumProperty.Register(nameof(DockFill),
        typeof(bool), typeof(Popup), new PropertyMetadata(false));

    public static readonly AdamantiumProperty FillWindowProperty = AdamantiumProperty.Register(nameof(FillWindow),
        typeof(bool), typeof(Popup), new PropertyMetadata(false));

    public static readonly AdamantiumProperty KeepOpenProperty = AdamantiumProperty.Register(nameof(KeepOpen),
        typeof(bool), typeof(Popup), new PropertyMetadata(true));

    public static readonly AdamantiumProperty IgnoreTargetPressProperty = AdamantiumProperty.Register(nameof(IgnoreTargetPress),
        typeof(bool), typeof(Popup), new PropertyMetadata(false));

    public static readonly AdamantiumProperty InitialFocusProperty = AdamantiumProperty.Register(nameof(InitialFocus),
        typeof(InputUIComponent), typeof(Popup), new PropertyMetadata(null, static (a, _) =>
        {
            if (a is Popup { _isShowing: true } popup)
            {
                popup.FocusInitially();
            }
        }));

    /// <summary>Whether a click on this button closes the popup it is shown in, once its command has run - a card's "Go"
    /// or "Apply".</summary>
    public static readonly AdamantiumProperty ClosesOnClickProperty = AdamantiumProperty.RegisterAttached("ClosesOnClick",
        typeof(bool), typeof(ButtonBase), new PropertyMetadata(false));

    private IPopupHost _host;   // the window layer this popup is registered with while open
    private PointerPressedEventHandler _lightDismiss;   // window preview-press handler while an open, !KeepOpen popup is shown
    private KeyEventHandler _escapeDismiss;          // ...and its keyboard half (Escape)
    private IInputComponent _escapeContentRoot;      // the popup's own content root, hooked alongside the window (see HookEscape)
    private RoutedEventHandler _contentClick;
    private KeyEventHandler _contentEnter;
    private IInputComponent _contentRoot;
    private IInputComponent _focusedAtOpen;

    public static bool GetClosesOnClick(IAdamantiumComponent element) => element.GetValue<bool>(ClosesOnClickProperty);

    public static void SetClosesOnClick(IAdamantiumComponent element, bool value) =>
        element.SetValue(ClosesOnClickProperty, value);

    public bool IsOpen
    {
        get => GetValue<bool>(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    [Content]
    public IMeasurableComponent Child
    {
        get => GetValue<IMeasurableComponent>(ChildProperty);
        set => SetValue(ChildProperty, value);
    }

    /// <summary>Lock-free mirror of <see cref="Child"/> (updated in OnChildChanged). The popup layer reads this on the render
    /// thread WHILE holding its own lock; reading <see cref="Child"/> there instead takes the component property lock under
    /// that lock, which deadlocks against a popup closing (its IsOpen SetValue holds the property lock, then wants the layer
    /// lock). A plain reference read is atomic - same "hot paths read fields, not the property system" rule as Visibility.</summary>
    internal IMeasurableComponent ChildValue { get; private set; }

    /// <summary>A template for the popup's <see cref="Child"/>, built LAZILY on the first <see cref="Open"/> instead of
    /// eagerly with the owner's template. For heavy content that is pointless to build until shown (a menu submenu's card +
    /// items host, otherwise built + themed inside every MenuItem, even leaves that never open). Ignored once Child is set.</summary>
    public ControlTemplate ChildTemplate
    {
        get => GetValue<ControlTemplate>(ChildTemplateProperty);
        set => SetValue(ChildTemplateProperty, value);
    }

    /// <summary>Raised right after <see cref="ChildTemplate"/> is built into <see cref="Child"/> (once, on first open) so the
    /// owner can wire up named parts inside the freshly built content (e.g. a MenuItem connecting its ItemsPresenter).</summary>
    public event EventHandler ContentBuilt;

    private TemplateResult _deferredContent;

    /// <summary>Finds a named element inside the lazily-built <see cref="ChildTemplate"/> content (null before first open).</summary>
    internal IAdamantiumComponent FindContentChild(string name) => _deferredContent?.GetComponentByName(name);

    /// <summary>The element the popup positions against. Defaults to the element the popup is declared under.</summary>
    public UIComponent PlacementTarget
    {
        get => GetValue<UIComponent>(PlacementTargetProperty);
        set => SetValue(PlacementTargetProperty, value);
    }

    public PlacementMode Placement
    {
        get => GetValue<PlacementMode>(PlacementProperty);
        set => SetValue(PlacementProperty, value);
    }

    /// <summary>How the popup lines up with the target's side it opens on. Centered by default.</summary>
    public PlacementAlignment PlacementAlignment
    {
        get => GetValue<PlacementAlignment>(PlacementAlignmentProperty);
        set => SetValue(PlacementAlignmentProperty, value);
    }

    /// <summary>Placed <see cref="PlacementMode.Relative"/>, the corner of the target its offsets are from - the popup's
    /// same corner stands there. The top-left by default.</summary>
    public PlacementCorner RelativeCorner
    {
        get => GetValue<PlacementCorner>(RelativeCornerProperty);
        set => SetValue(RelativeCornerProperty, value);
    }

    public double HorizontalOffset
    {
        get => GetValue<double>(HorizontalOffsetProperty);
        set => SetValue(HorizontalOffsetProperty, value);
    }

    public double VerticalOffset
    {
        get => GetValue<double>(VerticalOffsetProperty);
        set => SetValue(VerticalOffsetProperty, value);
    }

    /// <summary>When the popup would overflow the window past the target on the placement axis, flip to the opposite side
    /// if that fits better (a Bottom popup opens above when there's not enough room below). Default false (clamp only).</summary>
    public bool FlipToFit
    {
        get => GetValue<bool>(FlipToFitProperty);
        set => SetValue(FlipToFitProperty, value);
    }

    /// <summary>Kept wholly on its side of the target: the child is measured against the room there - below the target
    /// for <see cref="PlacementMode.Bottom"/>, above it for Top, beside it for Left and Right - instead of the whole
    /// window, so keeping it inside the window never pushes it over what it belongs to. What does not fit is the
    /// content's to scroll or shrink. For a drawer opening out of a strip, which must leave the strip in sight.</summary>
    public bool StaysBesideTarget
    {
        get => GetValue<bool>(StaysBesideTargetProperty);
        set => SetValue(StaysBesideTargetProperty, value);
    }

    /// <summary>When set, the child is docked to that EDGE OF THE WINDOW (not positioned against a target): pinned to the
    /// edge on the perpendicular axis, and along the edge either stretched to the window (child alignment = Stretch on the
    /// cross axis) or sized to its content and aligned by the child's Horizontal/VerticalAlignment. Used by SlidePanel.</summary>
    public Dock? DockEdge
    {
        get => GetValue<Dock?>(DockEdgeProperty);
        set => SetValue(DockEdgeProperty, value);
    }

    /// <summary>When edge-docked, also fill the MAIN (thickness) axis with the window - a full-window panel. Default
    /// false (the main axis is the child's content/explicit size). The cross axis always fills the window.</summary>
    public bool DockFill
    {
        get => GetValue<bool>(DockFillProperty);
        set => SetValue(DockFillProperty, value);
    }

    /// <summary>Fill the ENTIRE window (both axes) at the origin - a full-window overlay (a modal scrim / backdrop). Unlike
    /// <see cref="DockEdge"/> this carries no edge semantics; it just covers the window. Takes precedence over DockEdge.</summary>
    public bool FillWindow
    {
        get => GetValue<bool>(FillWindowProperty);
        set => SetValue(FillWindowProperty, value);
    }

    /// <summary>When false, the popup LIGHT-DISMISSES: a mouse press outside its overlay (and outside the element it opened
    /// against) closes it. Default true = stays open until closed explicitly (WPF's StaysOpen). Lets any flyout - a dropdown,
    /// the tab-overflow list, ... - get click-outside-to-close WITHOUT re-implementing the window hook in each control.</summary>
    public bool KeepOpen
    {
        get => GetValue<bool>(KeepOpenProperty);
        set => SetValue(KeepOpenProperty, value);
    }

    /// <summary>When light-dismissing (KeepOpen=false), whether a press on the PlacementTarget is IGNORED (not a dismiss).
    /// Set true when the target is the toggle that opens/closes the popup (a dropdown header, the tab ▾): the target's own
    /// click then closes it, instead of light-dismiss closing then the toggle re-opening. Default false - e.g. a context
    /// menu, whose target is just the anchored element, dismisses on a press there like anywhere else outside it.</summary>
    public bool IgnoreTargetPress
    {
        get => GetValue<bool>(IgnoreTargetPressProperty);
        set => SetValue(IgnoreTargetPressProperty, value);
    }

    /// <summary>The element inside the popup that takes the keyboard as it opens - a card's first field, so what is typed
    /// after the shortcut that opened it goes there. One that is not shown in the popup then, or cannot take the keyboard,
    /// is passed over; null leaves the keyboard where it was.</summary>
    public InputUIComponent InitialFocus
    {
        get => GetValue<InputUIComponent>(InitialFocusProperty);
        set => SetValue(InitialFocusProperty, value);
    }

    /// <summary>Raised when the popup closes (explicitly OR via light-dismiss) so an owner can sync its UI - e.g. un-press
    /// the toggle that opened it. Not raised when an already-closed popup is closed again.</summary>
    public event EventHandler Closed;

    /// <summary>Explicit target, else the element this popup is declared under.</summary>
    internal UIComponent EffectiveTarget => PlacementTarget ?? VisualParent as UIComponent;

    // The focus of the context the popup stands in: one built in code is in none itself, only what it is placed on.
    private KeyboardFocus AnchorFocus => ((IUIComponent)EffectiveTarget ?? this).UIContext?.Focus;

    // A popup occupies NO space in its own parent - its child lives in the window's popup layer.
    protected override Size<double> MeasureOverride(Size<double> availableSize) => Size<double>.Zero;
    protected override Size<double> ArrangeOverride(Size<double> finalSize) => Size<double>.Zero;

    private static void OnIsOpenChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var popup = (Popup)a;
        if ((bool)e.NewValue) popup.Open(); else popup.Close();
    }

    private static void OnChildChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var popup = (Popup)a;
        popup.ChildValue = e.NewValue as IMeasurableComponent;   // keep the lock-free mirror in step (Child is only ever set at Local priority)
        // Logical child only (for DataContext inheritance) - NOT a visual child, so the main layout/render never draws
        // it in place; the popup layer measures/arranges/renders it in the overlay.
        popup.ChangeLogicalChild(ChildProperty, e.OldValue, e.NewValue);
        if (popup._isShowing)
        {
            // The new content belongs to the window the old one did: what walks out of an overlay - the focus ring, the
            // window remembering where its keyboard was - finds the way back through this record.
            if (e.OldValue is IUIComponent oldRoot && OverlayRootHost.TryGetValue(oldRoot, out var host))
            {
                UnregisterOverlayRoot(oldRoot);
                if (e.NewValue is IUIComponent newRoot) RegisterOverlayRoot(newRoot, host, popup);
            }

            popup.UnhookContent();
            popup.HookContent();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsOpen) Open();   // IsOpen may have been set before the popup entered the tree
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Close();
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Closes, and discards the content along with the popup. It is not a visual child, so a template the popup
    /// is part of neither reaches it when torn down nor stamps it as one of its parts. What the content shows for others
    /// stays: the items an items presenter in it shows, what a content presenter in it was handed through a binding, and
    /// anything already back in a tree.</summary>
    protected override void OnDiscarded()
    {
        base.OnDiscarded();
        Close();

        if (Child is not UIComponent { RootVisual: null, IsDiscarded: false, IsAwaitingReturn: false } child)
        {
            return;
        }

        var gone = new List<IFundamentalUIComponent>();
        CollectOwned(child, gone);
        DiscardedVisuals.Publish(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(gone));
    }

    private static void CollectOwned(IUIComponent node, List<IFundamentalUIComponent> gone)
    {
        if (node is UIComponent { RootVisual: not null })
        {
            return;
        }

        if (node is IFundamentalUIComponent fundamental)
        {
            gone.Add(fundamental);
        }

        if (node is ItemsPresenter or ContentPresenter { ShowsHandedContent: true })
        {
            return;
        }

        foreach (var child in node.VisualChildren)
        {
            CollectOwned(child, gone);
        }
    }

    // Overlay content has no visual path back to its window, so each overlay root records its window here; weak-keyed
    // so closed content is collectable.
    private static readonly ConditionalWeakTable<IUIComponent, IPopupHost> OverlayRootHost = new();

    private static readonly ConditionalWeakTable<IUIComponent, Popup> OverlayRootPopup = new();

    // Called by PopupLayer.Add, which every route onto the overlay goes through.
    internal static void RegisterOverlayRoot(IUIComponent overlayRoot, IPopupHost host, Popup popup)
    {
        OverlayRootHost.AddOrUpdate(overlayRoot, host);
        OverlayRootPopup.AddOrUpdate(overlayRoot, popup);
    }

    internal static void UnregisterOverlayRoot(IUIComponent overlayRoot)
    {
        OverlayRootHost.Remove(overlayRoot);
        OverlayRootPopup.Remove(overlayRoot);
    }

    internal static Popup PopupOf(IUIComponent overlayRoot) =>
        OverlayRootPopup.TryGetValue(overlayRoot, out var popup) ? popup : null;

    /// <summary>The window whose overlay hosts <paramref name="element"/>, or null outside an open popup.</summary>
    public static IPopupHost HostOf(IUIComponent element)
    {
        for (var node = element; node != null; node = node.VisualParent)
        {
            if (OverlayRootHost.TryGetValue(node, out var host)) return host;
        }

        return null;
    }

    private void Open()
    {
        // First open: realize the deferred content (build + theme it NOW, not in the owner's template). A leaf whose submenu
        // never opens never runs this, which is the whole point - it drops the submenu card/items-host cost off every row.
        if (Child == null && ChildTemplate != null)
        {
            _deferredContent = ChildTemplate.Build(this);
            if (_deferredContent?.RootComponent is IMeasurableComponent built)
            {
                Child = built;   // OnChildChanged logical-parents (and themes) it
                ContentBuilt?.Invoke(this, EventArgs.Empty);
            }
        }
        if (_host != null || Child == null) return;
        // Find the window (popup host) from the TARGET's tree, falling back to the popup's own. A declared popup finds it by
        // walking visual ancestors; a popup opened inside an overlay (a submenu) has no such path, so also consult the host
        // recorded on each overlay root when it was hosted (below). The target is always the anchor we position against.
        IUIComponent anchor = EffectiveTarget ?? this;
        _host = FindPopupHost(anchor) ?? FindPopupHost(this);
        if (_host == null) return;   // not in a window yet; OnAttachedToVisualTree retries
        _focusReturn.Capture(AnchorFocus);   // where the keyboard was, so closing can put it back
        _host.PopupLayer.Add(this);
        _isShowing = true;
        if (!KeepOpen) HookLightDismiss();   // click-outside-to-close, hosted centrally here (see OnGlobalPreviewDown)
        if (DismissOnEscape) HookEscape();   // ...and Escape, which a KeepOpen drawer wants just as much
        HookContent();
        FocusInitially();
        AnnounceShown(AutomationEvent.MenuOpened);
    }

    private void FocusInitially()
    {
        LayerPass -= OnFocusPass;
        _focusedAtOpen = AnchorFocus?.Focused;
        if (!TryFocusInitially())
        {
            LayerPass += OnFocusPass;
        }
    }

    private void OnFocusPass(object sender, EventArgs e)
    {
        LayerPass -= OnFocusPass;
        if (ReferenceEquals(AnchorFocus?.Focused, _focusedAtOpen))
        {
            TryFocusInitially();
        }

        _focusedAtOpen = null;
    }

    private bool TryFocusInitially()
    {
        if (InitialFocus is not { } target)
        {
            return true;
        }

        if (target.RootVisual == null || !IsShownInside(target))
        {
            return false;
        }

        return FocusManager.Focus(target, AnchorFocus?.IsFocusVisible == true ? NavigationMethod.Tab : NavigationMethod.Unspecified);
    }

    private bool IsShownInside(IUIComponent element)
    {
        for (var node = element; node != null; node = node.VisualParent)
        {
            if (node.Visibility != Visibility.Visible)
            {
                return false;
            }

            if (ReferenceEquals(node, ChildValue))
            {
                return true;
            }
        }

        return false;
    }

    private void AnnounceShown(AutomationEvent shown)
    {
        if (!AutomationEvents.IsListening) return;
        AutomationEvents.Raise(Child, shown);
        AutomationEvents.Raise(EffectiveTarget ?? this, AutomationEvent.StructureChanged);
    }

    /// <summary>Raised once per frame while this popup is on the layer, from the pass that lays its content out - the
    /// only place that happens. What waits on it retries until its own condition holds; there is no single "ready"
    /// instant to hand out, because the content keeps being re-measured as it changes.</summary>
    internal event EventHandler LayerPass;

    internal void NotifyLayerPass() => LayerPass?.Invoke(this, EventArgs.Empty);

    private readonly FocusReturn _focusReturn = new();

    // Showing, which is neither IsOpen (already written by the time Close runs) nor having a host (a detach drops it).
    private bool _isShowing;

    private void Close()
    {
        // State settled FIRST: everything below runs input and layout, and a click landing there re-enters through IsOpen.
        var wasOpen = _isShowing;
        var host = _host;
        _isShowing = false;
        _host = null;

        LayerPass -= OnFocusPass;
        _focusedAtOpen = null;
        UnhookLightDismiss(host);
        UnhookEscape(host);
        UnhookContent();
        host?.PopupLayer.Remove(this);   // the layer un-records the overlay root - see PopupLayer.Remove
        // The focus goes back to whatever opened this - but only if it is still in here, where it is about to be
        // stranded. See FocusReturn.
        if (wasOpen) _focusReturn.Restore(Child, VisualParent as IUIComponent ?? PlacementTarget);
        if (wasOpen) Closed?.Invoke(this, EventArgs.Empty);
        if (wasOpen) AnnounceShown(AutomationEvent.MenuClosed);
    }

    // Light dismiss (KeepOpen == false): a preview mouse-press that is neither inside THIS popup's overlay (its card or a
    // nested popup opened from it) nor on the element it opened against closes it. Hooking the window's preview stream is
    // the ONE place this lives now, instead of being re-implemented in every flyout control.
    private void HookLightDismiss()
    {
        if (RootOf(_host) is not { } root) return;
        _lightDismiss ??= OnGlobalPreviewDown;
        root.AddHandler(PointerEvents.PreviewPointerPressedEvent, _lightDismiss, handledEventsToo: true);
        _host.PopupLayer.LightDismissable.Add(this);
        _host.PopupLayer.ToolTips.FlyoutOpened();
    }

    // The root the host is shown in, whose preview streams every press and key there passes: the window itself, or the
    // scene's overlay for a plate - a press on another plate dismisses too, as one elsewhere in a window does.
    private static IInputComponent RootOf(IPopupHost host) =>
        ((host as IUIComponent)?.RootVisual ?? host as IUIComponent) as IInputComponent;

    /// <summary>Whether a flyout is open in <paramref name="node"/>'s window that it is not inside: a hover card for it
    /// would be drawn over the flyout's rows. One open in another window covers nothing of this one.</summary>
    internal static bool IsBeneathOpenFlyout(IUIComponent node)
    {
        if (FindPopupHost(node) is not { } host) return false;
        foreach (var popup in host.PopupLayer.LightDismissable)
        {
            if (!popup.IsWithinOwnOverlay(node))
            {
                return true;
            }
        }

        return false;
    }

    private void UnhookLightDismiss(IPopupHost host = null)
    {
        var from = host ?? _host;
        from?.PopupLayer.LightDismissable.Remove(this);
        if (_lightDismiss != null && RootOf(from) is { } root)
            root.RemoveHandler(PointerEvents.PreviewPointerPressedEvent, _lightDismiss);
    }

    // Escape is hooked SEPARATELY from the mouse dismiss, because the two are not the same question. Click-outside is
    // about a flyout that any stray press should take away (KeepOpen). Escape is about ANY temporary layer over the
    // page - a drawer stays put when you click the page behind it, and still has to answer Escape.
    private void HookEscape()
    {
        if (RootOf(_host) is not { } root) return;
        _escapeDismiss ??= OnGlobalPreviewKey;
        root.AddHandler(Keyboard.PreviewKeyDownEvent, _escapeDismiss, handledEventsToo: true);

        // ...and on the popup's own content root, a separate tree whose key route never passes the window. The handler
        // acts only for the innermost popup, so both firing is harmless.
        _escapeContentRoot = Child as IInputComponent;
        _escapeContentRoot?.AddHandler(Keyboard.PreviewKeyDownEvent, _escapeDismiss, handledEventsToo: true);

        _host.PopupLayer.EscapeDismissable.Add(this);
    }

    private void UnhookEscape(IPopupHost host = null)
    {
        var from = host ?? _host;
        from?.PopupLayer.EscapeDismissable.Remove(this);
        if (_escapeDismiss == null) return;
        if (RootOf(from) is { } root) root.RemoveHandler(Keyboard.PreviewKeyDownEvent, _escapeDismiss);
        // Remove from the SAME object it was added to: Child can be swapped while the popup is open.
        _escapeContentRoot?.RemoveHandler(Keyboard.PreviewKeyDownEvent, _escapeDismiss);
        _escapeContentRoot = null;
    }

    /// <summary>Escape dismisses this popup (default true). Off for a popup that is not a temporary layer at all - a
    /// docked surface that happens to be portalled through one.</summary>
    public static readonly AdamantiumProperty DismissOnEscapeProperty = AdamantiumProperty.Register(
        nameof(DismissOnEscape), typeof(bool), typeof(Popup), new PropertyMetadata(true));

    public bool DismissOnEscape
    {
        get => GetValue<bool>(DismissOnEscapeProperty);
        set => SetValue(DismissOnEscapeProperty, value);
    }

    /// <summary>Escape was pressed on this popup. A host that OWNS it - a drawer that must slide out rather than
    /// vanish - handles this and closes itself; left unhandled, the popup simply closes.</summary>
    public event EventHandler<RoutedEventArgs> DismissRequested;

    /// <remarks>On the window's PREVIEW stream because a popup lives in the overlay layer and not in the visual tree of
    /// whatever opened it - a key pressed with the focus anywhere else would never travel through it. Only the
    /// innermost open popup acts, and it marks the key handled, so one Escape closes one level instead of collapsing
    /// the whole stack.</remarks>
    private void OnGlobalPreviewKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.Handled) return;
        var open = _host?.PopupLayer.EscapeDismissable;
        if (open == null || open.Count == 0 || !ReferenceEquals(open[^1], this)) return;

        // A form in it with a Cancel button: Escape is that button, as in a window - a ribbon's backstage steps back from
        // its form to its page instead of closing with what was typed. The next Escape closes it.
        if (_contentRoot != null && Button.PressDefaultOrCancel(_contentRoot, e))
        {
            return;
        }

        var args = new RoutedEventArgs();
        DismissRequested?.Invoke(this, args);
        if (!args.Handled)
        {
            Dismiss();
        }

        e.Handled = true;
    }

    private void OnGlobalPreviewDown(object sender, PointerPressedEventArgs e) => PressedAt(e.OriginalSource as IUIComponent);

    /// <summary>A press on <paramref name="pressed"/> - none for one beside everything shown: closes it unless inside its
    /// overlay or on the target that toggles it.</summary>
    internal void PressedAt(IUIComponent pressed)
    {
        if (pressed == null)
        {
            Dismiss();
            return;
        }

        if (IsWithinOwnOverlay(pressed)) return;      // inside my overlay (or a nested popup opened from it) - keep open
        if (IgnoreTargetPress && IsWithin(pressed, EffectiveTarget)) return;   // on the toggle target - it handles the close itself
        Dismiss();
    }

    private void Dismiss() => SetCurrentValue(IsOpenProperty, false);

    private void HookContent()
    {
        _contentRoot = Child as IInputComponent;
        if (_contentRoot == null)
        {
            return;
        }

        _contentClick ??= OnContentClick;
        _contentEnter ??= OnContentKey;
        _contentRoot.AddHandler(ButtonBase.ClickEvent, _contentClick, handledEventsToo: true);
        _contentRoot.AddHandler(Keyboard.KeyDownEvent, _contentEnter, handledEventsToo: true);
    }

    private void UnhookContent()
    {
        if (_contentRoot == null)
        {
            return;
        }

        _contentRoot.RemoveHandler(ButtonBase.ClickEvent, _contentClick);
        _contentRoot.RemoveHandler(Keyboard.KeyDownEvent, _contentEnter);
        _contentRoot = null;
    }

    private void OnContentClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is ButtonBase button && GetClosesOnClick(button))
        {
            Dismiss();
        }
    }

    // Enter presses the content's IsDefault button, Escape its IsCancel one - as in a window. Escape on a popup that
    // closes on it is taken on the window's preview stream first (OnGlobalPreviewKey), which asks the same.
    private void OnContentKey(object sender, KeyEventArgs e)
    {
        if (_contentRoot != null)
        {
            Button.PressDefaultOrCancel(_contentRoot, e);
        }
    }

    private static bool IsWithin(IUIComponent node, IUIComponent ancestor)
    {
        if (ancestor == null) return false;
        for (var n = node; n != null; n = n.VisualParent)
            if (ReferenceEquals(n, ancestor)) return true;
        return false;
    }

    /// <summary>The window <paramref name="anchor"/> stands in - walked up the tree, or the one whose overlay holds it -,
    /// for what it shows over itself there: a card on an element in a second window goes on that one. Null for an element
    /// in no window.</summary>
    // Also used by a menu to find its window (for capping submenu scroll height) - its overlay rows have no visual path back.
    public static IPopupHost FindPopupHost(IUIComponent anchor)
    {
        for (var node = anchor; node != null; node = node.VisualParent)
        {
            if (node is IPopupHost host) return host;                            // in the main window tree
            if (OverlayRootHost.TryGetValue(node, out var recorded)) return recorded;   // inside an already-open overlay
        }
        return null;
    }

    private bool IsWithinOwnOverlay(IUIComponent node)
    {
        var root = OverlayRootOf(node);
        while (root != null)
        {
            if (ReferenceEquals(root, ChildValue))
            {
                return true;
            }

            if (!OverlayRootPopup.TryGetValue(root, out var shownBy))
            {
                return false;
            }

            root = OverlayRootOf(shownBy);
        }

        return false;
    }

    private static IUIComponent OverlayRootOf(IUIComponent node)
    {
        for (var n = node; n != null; n = n.VisualParent ?? (n as IFundamentalUIComponent)?.LogicalParent as IUIComponent)
        {
            if (OverlayRootPopup.TryGetValue(n, out _))
            {
                return n;
            }
        }

        return null;
    }

    /// <summary>A MaxHeight that keeps a scrollable flyout (a long menu) inside <paramref name="host"/>'s window with a small
    /// margin - so it scrolls rather than clipping; unbounded when the window size isn't known yet.</summary>
    internal static double WindowHeightCap(IPopupHost host)
    {
        var windowHeight = host?.PopupLayer?.WindowSize.Height ?? 0;
        return windowHeight > 24 ? windowHeight - 24 : double.PositiveInfinity;
    }

    // IContainer: the AUML loader sets Child via the [Content] property.
    public void AddOrSetChildComponent(object component) { if (component is IMeasurableComponent c) Child = c; }
    public void RemoveAllChildComponents() => Child = null;
    public IReadOnlyList<object> GetChildComponents() => Child != null ? [Child] : [];
    public void InsertChildComponent(int index, object component) { if (component is IMeasurableComponent c) Child = c; }
    public void RemoveChildComponentAt(int index) => Child = null;
}
