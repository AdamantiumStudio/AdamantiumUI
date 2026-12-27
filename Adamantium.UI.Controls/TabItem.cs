using System.Linq;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>
/// A tab in a <see cref="TabControl"/>: a clickable <see cref="Header"/> shown in the tab strip, plus the
/// <see cref="ContentControl.Content"/> that fills the control's body while this tab is selected. Clicking the header
/// selects it. Like every item container its <see cref="IsSelected"/> state is driven BY the owning TabControl, so it
/// stays correct as tabs are added/removed; the rest/hover/selected chrome is projected from the theme via triggers.
/// </summary>
public class TabItem : ContentControl, ISelectable, ISpringLoadable
{
    // A tab's Content is its page, drawn by the TabControl's body, so a template-less tab (mid theme swap) must not host
    // it in the strip.
    protected override bool HostsContentWithoutTemplate => false;

    private TabControl _pageShownBy;

    internal override bool HoldsContent => _pageShownBy != null;

    /// <summary><paramref name="tabs"/> shows this tab's page, or no longer: the tab holds its page while a TabControl
    /// shows it. Only the one showing it can say it no longer does - a tab moved between two says so to both.</summary>
    internal void ShowPage(TabControl tabs, bool shown)
    {
        if (shown)
        {
            var was = HoldsContent;
            _pageShownBy = tabs;
            if (!was) ChangeContent(null, Content);
        }
        else if (ReferenceEquals(_pageShownBy, tabs))
        {
            _pageShownBy = null;
            ChangeContent(Content, null);
        }
    }

    // The page's template set after the tab was chosen - its style's, applied late - reaches the page shown.
    protected override void OnPropertyChanged(AdamantiumPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_pageShownBy != null &&
            (e.Property == ContentTemplateProperty || e.Property == ContentTemplateSelectorProperty))
        {
            _pageShownBy.ChooseSelectedTemplate();
        }
    }

    public static readonly AdamantiumProperty HeaderProperty = AdamantiumProperty.Register(nameof(Header),
        typeof(object), typeof(TabItem), new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure,
            (a, e) => ((TabItem)a).ChangeLogicalChild(HeaderProperty, e.OldValue, e.NewValue)));

    // How a data Header is projected into the strip. The template's header presenter binds these; the owning TabControl
    // flows its ItemTemplate/ItemTemplateSelector here for generated (data-bound) tabs, so a header VM renders as a
    // proper visual (e.g. a TextBlock bound to its Header) instead of ToString(). Null = the header hosts as-is.
    public static readonly AdamantiumProperty HeaderTemplateProperty = AdamantiumProperty.Register(nameof(HeaderTemplate),
        typeof(DataTemplate), typeof(TabItem),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, OnHeaderTemplateChanged));

    // Dirty the header presenter too: it learns of the template through a batched TemplateBinding and would otherwise
    // report the old size.
    private static void OnHeaderTemplateChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is TabItem tab && tab.GetTemplateChild("PART_ContentPresenter") is IMeasurableComponent presenter)
        {
            presenter.InvalidateMeasure();
        }
    }

    public static readonly AdamantiumProperty HeaderTemplateSelectorProperty = AdamantiumProperty.Register(nameof(HeaderTemplateSelector),
        typeof(DataTemplateSelector), typeof(TabItem), new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure));

    public static readonly AdamantiumProperty IsSelectedProperty = AdamantiumProperty.Register(nameof(IsSelected),
        typeof(bool), typeof(TabItem), new PropertyMetadata(false, PropertyMetadataOptions.AffectsRender,
            (a, e) => AutomationEvents.RaiseSelected((TabItem)a, (bool)e.NewValue)));

    // State brushes the default template's triggers project onto the tab chrome (hover / selected). Exposed as properties
    // so ONE template serves every state - the theme just sets these. Null = no change in that state.
    public static readonly AdamantiumProperty BackgroundPointerOverProperty = AdamantiumProperty.Register(
        nameof(BackgroundPointerOver), typeof(Brush), typeof(TabItem), new PropertyMetadata(default(Brush)));

    public static readonly AdamantiumProperty BackgroundSelectedProperty = AdamantiumProperty.Register(
        nameof(BackgroundSelected), typeof(Brush), typeof(TabItem), new PropertyMetadata(default(Brush)));

    public static readonly AdamantiumProperty ForegroundSelectedProperty = AdamantiumProperty.Register(
        nameof(ForegroundSelected), typeof(Brush), typeof(TabItem), new PropertyMetadata(default(Brush)));

    /// <summary>The tab's icon as data, drawn by <see cref="IconTemplate"/>; data because the strip and overflow flyout
    /// each build their own visual.</summary>
    public static readonly AdamantiumProperty IconProperty = AdamantiumProperty.Register(nameof(Icon),
        typeof(object), typeof(TabItem), new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, OnIconChanged));

    /// <summary>Whether this tab has an icon at all - the one thing a template needs to know about
    /// <see cref="Icon"/> that a template binding cannot answer (a presenter fed nothing still reserves its own margin,
    /// which is 6px of dead space in every tab without one, and it shows the moment the strip turns narrow). Folded here
    /// like <see cref="ShowCloseButton"/>, so the theme collapses the icon slot with a plain trigger.</summary>
    public static readonly AdamantiumProperty HasIconProperty = AdamantiumProperty.Register(nameof(HasIcon),
        typeof(bool), typeof(TabItem), new PropertyMetadata(false));

    private static void OnIconChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is TabItem tab)
        {
            tab.HasIcon = e.NewValue != null;
        }
    }

    /// <summary>How to draw <see cref="Icon"/>. An EFFECTIVE value pulled from the owning
    /// <see cref="TabControl.IconTemplate"/>, so one template serves every tab in a strip; set it here to override it
    /// for a single tab.</summary>
    public static readonly AdamantiumProperty IconTemplateProperty = AdamantiumProperty.Register(nameof(IconTemplate),
        typeof(DataTemplate), typeof(TabItem), new PropertyMetadata(null, OnIconTemplateChanged));

    // Set by anyone but the strip - locally, by a style - the template is the tab's own, and the strip leaves it be.
    private static void OnIconTemplateChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is TabItem { _syncingIconTemplate: false } tab)
        {
            tab._iconTemplateFromStrip = false;
        }
    }

    // Close button (see TabControl.ShowCloseButton). IsClosable is the per-tab opt-out (author it False to keep a pinned
    // tab open). ShowCloseButton + CloseButtonTemplate are EFFECTIVE values pulled from the owning TabControl on attach
    // (so authored + generated tabs behave alike); the tab template binds the button's visibility/look to them.
    public static readonly AdamantiumProperty IsClosableProperty = AdamantiumProperty.Register(nameof(IsClosable),
        typeof(bool), typeof(TabItem), new PropertyMetadata(true, OnCloseConfigChanged));

    /// <summary>This tab does not go with a bulk close, and it lives in the strip's PINNED row rather than among
    /// the tabs that come and go (see <see cref="TabControl.PinnedTabsPlacement"/>).</summary>
    public static readonly AdamantiumProperty IsPinnedProperty = AdamantiumProperty.Register(nameof(IsPinned),
        typeof(bool), typeof(TabItem), new PropertyMetadata(false, OnIsPinnedChanged));


    /// <summary>This tab's page can not be used now: while the tab is selected its owner covers the page with a busy
    /// indicator and disables it (<see cref="TabControl.IsSelectedTabBusy"/>), and the tab itself stays to be chosen,
    /// moved and closed.</summary>
    public static readonly AdamantiumProperty IsBusyProperty = AdamantiumProperty.Register(nameof(IsBusy),
        typeof(bool), typeof(TabItem), new PropertyMetadata(false));

    public bool IsBusy
    {
        get => GetValue<bool>(IsBusyProperty);
        set => SetValue(IsBusyProperty, value);
    }

    // Whoever set it - the button, a menu, a view-model - the button must end up showing it.
    private static void OnIsPinnedChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
        => ((TabItem)a).SyncPinButtonState();
    public static readonly AdamantiumProperty ShowCloseButtonProperty = AdamantiumProperty.Register(nameof(ShowCloseButton),
        typeof(bool), typeof(TabItem), new PropertyMetadata(false));

    public static readonly AdamantiumProperty CloseButtonTemplateProperty = AdamantiumProperty.Register(nameof(CloseButtonTemplate),
        typeof(ControlTemplate), typeof(TabItem), new PropertyMetadata(null));

    // Pin button - the same arrangement as the close one: WHETHER it is there and WHAT it looks like are effective
    // values pulled from the owner, so a host restyles the button by handing the strip another template instead of
    // rewriting the tab's whole ControlTemplate.
    public static readonly AdamantiumProperty ShowPinButtonProperty = AdamantiumProperty.Register(nameof(ShowPinButton),
        typeof(bool), typeof(TabItem), new PropertyMetadata(false));

    public static readonly AdamantiumProperty PinButtonTemplateProperty = AdamantiumProperty.Register(nameof(PinButtonTemplate),
        typeof(ControlTemplate), typeof(TabItem), new PropertyMetadata(null));

    private static void OnCloseConfigChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
        => ((TabItem)a).SyncCloseButton();

    static TabItem()
    {
        // A tab is a keyboard-focus target (arrow-key navigation between tabs) - opt in, since the base default is now
        // false. Metadata priority, so a {Binding}/Style/Trigger can still override it.
        FocusableProperty.OverrideMetadata(typeof(TabItem), new PropertyMetadata(true));
        FontSizeProperty.OverrideMetadata(typeof(TabItem),
            new PropertyMetadata(13.0, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));
    }

    public TabItem() => AddHandler(Gestures.HoldingEvent, new HoldingEventHandler(OnHolding));

    /// <summary>Enter/Space OPENS the tab: picks it and steps into its page. Tab keeps walking the headers, which is how
    /// a strip is read; this is the way IN, so reaching the page never means tabbing past every other header.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.OriginalSource != this)
            return;

        if (e.Key is not (Key.Enter or Key.Space))
            return;

        Owner?.EnterTab(this);
        e.Handled = true;
    }

    /// <summary>The tab-strip label - a string or any UI content. Distinct from <see cref="ContentControl.Content"/>,
    /// which is the body shown when the tab is selected.</summary>
    public object Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    /// <summary>Template used to render a data <see cref="Header"/> in the strip. Set from the owning
    /// <see cref="ItemsControl.ItemTemplate"/> for generated tabs.</summary>
    public DataTemplate HeaderTemplate
    {
        get => GetValue<DataTemplate>(HeaderTemplateProperty);
        set => SetValue(HeaderTemplateProperty, value);
    }

    /// <summary>What marks this tab, drawn by <see cref="IconTemplate"/>. Data rather than a control - see the property
    /// declaration for why.</summary>
    public object Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <summary>True when <see cref="Icon"/> is set. Read it in a template trigger; it is maintained from Icon.</summary>
    public bool HasIcon
    {
        get => GetValue<bool>(HasIconProperty);
        private set => SetValue(HasIconProperty, value);
    }

    /// <summary>How <see cref="Icon"/> is drawn. Comes from the owning <see cref="TabControl.IconTemplate"/> unless set
    /// here.</summary>
    public DataTemplate IconTemplate
    {
        get => GetValue<DataTemplate>(IconTemplateProperty);
        set => SetValue(IconTemplateProperty, value);
    }

    /// <summary>Picks the header template per item (from the owning tab control's
    /// <see cref="ItemsControl.ItemTemplateSelector"/>).</summary>
    public DataTemplateSelector HeaderTemplateSelector
    {
        get => GetValue<DataTemplateSelector>(HeaderTemplateSelectorProperty);
        set => SetValue(HeaderTemplateSelectorProperty, value);
    }

    public bool IsSelected
    {
        get => GetValue<bool>(IsSelectedProperty);
        set => SetValue(IsSelectedProperty, value);
    }

    public Brush BackgroundPointerOver
    {
        get => GetValue<Brush>(BackgroundPointerOverProperty);
        set => SetValue(BackgroundPointerOverProperty, value);
    }

    public Brush BackgroundSelected
    {
        get => GetValue<Brush>(BackgroundSelectedProperty);
        set => SetValue(BackgroundSelectedProperty, value);
    }

    public Brush ForegroundSelected
    {
        get => GetValue<Brush>(ForegroundSelectedProperty);
        set => SetValue(ForegroundSelectedProperty, value);
    }

    /// <summary>Whether THIS tab may show a close button when the owning <see cref="TabControl.ShowCloseButton"/> is on.
    /// Author False to keep a pinned tab open. Default true.</summary>
    public bool IsClosable
    {
        get => GetValue<bool>(IsClosableProperty);
        set => SetValue(IsClosableProperty, value);
    }

    /// <summary>Whether this tab is pinned - left out of a bulk close and shown in the strip's pinned row.</summary>
    public bool IsPinned
    {
        get => GetValue<bool>(IsPinnedProperty);
        set => SetValue(IsPinnedProperty, value);
    }

    /// <summary>Whether this tab shows a pin button (effective value, from the owning strip).</summary>
    public bool ShowPinButton
    {
        get => GetValue<bool>(ShowPinButtonProperty);
        set => SetValue(ShowPinButtonProperty, value);
    }

    /// <summary>The look of that button, from the owning strip - swap it to restyle pinning everywhere at once.</summary>
    public ControlTemplate PinButtonTemplate
    {
        get => GetValue<ControlTemplate>(PinButtonTemplateProperty);
        set => SetValue(PinButtonTemplateProperty, value);
    }

    /// <summary>Effective close-button visibility for this tab (owner's ShowCloseButton AND this tab's IsClosable),
    /// pulled from the owning TabControl. The tab template binds the button's visibility to it.</summary>
    public bool ShowCloseButton
    {
        get => GetValue<bool>(ShowCloseButtonProperty);
        set => SetValue(ShowCloseButtonProperty, value);
    }

    /// <summary>The close button's look, pulled from <see cref="TabControl.CloseButtonTemplate"/>.</summary>
    public ControlTemplate CloseButtonTemplate
    {
        get => GetValue<ControlTemplate>(CloseButtonTemplateProperty);
        set => SetValue(CloseButtonTemplateProperty, value);
    }

    private TabControl _closeOwner;
    private ButtonBase _closeButton;
    private ButtonBase _pinButton;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // Own-container tabs (authored <TabItem/>) get no PrepareContainer call, and the owner reflects selection only on
        // change - so a tab realized into the strip pulls its current state here, lighting up the initially-selected tab.
        if (this.GetVisualAncestors().OfType<TabControl>().FirstOrDefault() is { } owner)
        {
            IsSelected = owner.IsContainerSelected(this);
            IsStretched = owner.HasStretchedTab;
            IsSideTab = owner.TabStripPlacement is TabStripPlacement.Left or TabStripPlacement.Right;
            StripPlacement = owner.TabStripPlacement;
            // Pull the close-button config from the owner (authored + generated tabs alike) and follow later changes.
            _closeOwner = owner;
            _closeOwner.PropertyChanged += OnOwnerPropertyChanged;
            SyncCloseButton();
            SyncPinButton();
            SyncIconTemplate();
            // A generated tab realized after it was chosen: the owner follows it from now on.
            if (IsSelected) owner.SyncSelectedTabBusy();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_closeOwner != null)
        {
            _closeOwner.PropertyChanged -= OnOwnerPropertyChanged;
            _closeOwner = null;
        }
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        DetachParts();   // a template swap re-runs this; drop the old wiring first

        _closeButton = GetTemplateChild("PART_CloseButton") as ButtonBase;
        if (_closeButton != null) _closeButton.Click += OnCloseButtonClick;

        _pinButton = GetTemplateChild("PART_PinButton") as ButtonBase;
        if (_pinButton != null) _pinButton.Click += OnPinButtonClick;
        SyncPinButtonState();

        // The whole header is one stop, so Tab does not walk INTO it: without this the step past the current tab lands
        // on the close button of a tab you are not even on. They stay clickable - only out of the tab order.
        if (_closeButton != null)
            KeyboardNavigation.SetIsTabStop(_closeButton, false);

        if (_pinButton != null)
            KeyboardNavigation.SetIsTabStop(_pinButton, false);
    }

    /// <summary>Let the template's parts go when the template does - see ScrollBar.OnRemoveTemplate.</summary>
    public override void OnRemoveTemplate()
    {
        base.OnRemoveTemplate();
        DetachParts();
    }

    private void DetachParts()
    {
        if (_closeButton != null) _closeButton.Click -= OnCloseButtonClick;
        if (_pinButton != null) _pinButton.Click -= OnPinButtonClick;
        _closeButton = null;
        _pinButton = null;
    }

    /// <summary>A header the arrows moved to may be scrolled out of the strip - so bring it back into view, the same as
    /// selecting one does. Asked of the scroller this tab actually sits in: a PINNED tab is outside it (that is what
    /// makes it un-scrollable), and finds none, which is the right answer there.</summary>
    protected override void OnGotFocus(RoutedEventArgs e)
    {
        base.OnGotFocus(e);
        if (e.OriginalSource != this)
            return;

        this.GetVisualAncestors().OfType<TabStripScroller>().FirstOrDefault()?.ScrollIntoView(this);
    }


    // Owner's close config changed at runtime (e.g. ShowCloseButton toggled) -> re-sync this tab.
    private void OnOwnerPropertyChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property == TabControl.ShowCloseButtonProperty || e.Property == TabControl.CloseButtonTemplateProperty)
            SyncCloseButton();
        else if (e.Property == TabControl.ShowPinButtonProperty || e.Property == TabControl.PinButtonTemplateProperty)
            SyncPinButton();
        else if (e.Property == TabControl.IconTemplateProperty)
            SyncIconTemplate();
        else if (e.Property == TabControl.HasStretchedTabProperty && sender is TabControl owner)
            IsStretched = owner.HasStretchedTab;
        else if (e.Property == TabControl.TabStripPlacementProperty && sender is TabControl placed)
        {
            IsSideTab = placed.TabStripPlacement is TabStripPlacement.Left or TabStripPlacement.Right;
            StripPlacement = placed.TabStripPlacement;
        }
    }

    /// <summary>Which side of its tab control this tab's strip runs along, so a theme rounds the tab's outer corners and
    /// keeps the ones against the content square - rounded there, a tab under its panel left a notch at either side of
    /// where it joins it. Set by the owner, never authored.</summary>
    public static readonly AdamantiumProperty StripPlacementProperty = AdamantiumProperty.Register(
        nameof(StripPlacement), typeof(TabStripPlacement), typeof(TabItem), new PropertyMetadata(TabStripPlacement.Top));

    public TabStripPlacement StripPlacement
    {
        get => GetValue<TabStripPlacement>(StripPlacementProperty);
        internal set => SetValue(StripPlacementProperty, value);
    }

    /// <summary>This tab is in a SIDE strip (left or right). The tab itself is still an ordinary horizontal header - only
    /// a collapsed docking panel turns one on its side - but a column of them reads as a list, and a list's labels line up
    /// on the left rather than each floating in the middle of its own row. Set by the owner, never authored.</summary>
    public static readonly AdamantiumProperty IsSideTabProperty = AdamantiumProperty.Register(
        nameof(IsSideTab), typeof(bool), typeof(TabItem), new PropertyMetadata(false));

    public bool IsSideTab
    {
        get => GetValue<bool>(IsSideTabProperty);
        internal set => SetValue(IsSideTabProperty, value);
    }

    /// <summary>This tab fills its whole strip because it is the only one (see <see cref="TabControl.StretchSingleTab"/>).
    /// With nothing to choose between, the tab IS the title: the theme fills it with the accent instead of sliding an
    /// indicator under it. Set by the owner, never authored.</summary>
    public static readonly AdamantiumProperty IsStretchedProperty = AdamantiumProperty.Register(
        nameof(IsStretched), typeof(bool), typeof(TabItem), new PropertyMetadata(false));

    public bool IsStretched
    {
        get => GetValue<bool>(IsStretchedProperty);
        internal set => SetValue(IsStretchedProperty, value);
    }

    // Effective button state = owner shows close buttons AND this tab is closable; the look comes from the owner.
    private void SyncCloseButton()
    {
        var owner = _closeOwner ?? Owner;
        ShowCloseButton = owner is { ShowCloseButton: true } && IsClosable;
        CloseButtonTemplate = owner?.CloseButtonTemplate;
    }

    private void SyncPinButton()
    {
        var owner = _closeOwner ?? Owner;
        ShowPinButton = owner is { ShowPinButton: true };
        PinButtonTemplate = owner?.PinButtonTemplate;
    }

    /// <summary>The pin button: this tab changes rows. Nothing else happens here - the strip re-reads the split from the
    /// flag, which is the same path a menu command or a view-model takes.</summary>
    private void OnPinButtonClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;   // don't let the click fall through to tab selection / drag
        IsPinned = !IsPinned;
        SyncPinButtonState();
    }

    // Pinning is a STATE, not an action, so the button is a toggle and carries that state itself - which is what lets
    // its template draw the two apart (a hollow tack against a filled one). Pushed rather than bound: IsPinned can be
    // set from anywhere - the button, a menu, a view-model - and all of them must leave the button looking right.
    private void SyncPinButtonState()
    {
        if (_pinButton is ToggleButton toggle) toggle.IsChecked = IsPinned;
    }

    // One icon template for the whole strip, taken from the owner - unless this tab was given its own.
    private void SyncIconTemplate()
    {
        var owner = _closeOwner ?? Owner;
        if (owner?.IconTemplate == null || (IconTemplate != null && !_iconTemplateFromStrip))
        {
            return;
        }

        _syncingIconTemplate = true;
        IconTemplate = owner.IconTemplate;
        _syncingIconTemplate = false;
        _iconTemplateFromStrip = true;
    }

    private bool _iconTemplateFromStrip;
    private bool _syncingIconTemplate;

    private void OnCloseButtonClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;   // don't let the click fall through to tab selection / drag
        Owner?.RequestClose(this);
    }

    private Vector2<double> _pressPos;
    // A finger that went on to scroll the strip lifts elsewhere, and is not told of here.
    private Pointer _pressedBy;
    private bool _dragging;
    private readonly RowTap _tap = new();

    private TabControl Owner => this.GetVisualAncestors().OfType<TabControl>().FirstOrDefault();

    /// <summary>Spring-load: a drag has dwelled over this tab, so activate it (same path as a click) - the body swaps in
    /// and you can drop into its content.</summary>
    public void SpringLoad() => Owner?.SelectTab(this);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsEnabled || e.Handled || e.ChangedButton != MouseButtons.Left)
        {
            return;
        }

        e.Handled = true;
        if (_dragging)
        {
            // Another finger on the tab one carries already.
            return;
        }

        _pressPos = e.GetPosition(this);
        _pressedBy = e.Pointer;

        // Now, not at the threshold: pulled hard, the first move is already past the tab's edge. A finger may scroll.
        if (e.Pointer.Type != PointerType.Touch && Owner is { AllowTabDrag: true })
        {
            e.Pointer.Capture(this);
        }

        // A finger selects on its tap: one that goes on to scroll the strip selects nothing.
        if (Owner is not { } owner || !_tap.Begin(e, owner))
        {
            Pick();
        }
    }

    private void Pick()
    {
        Focus();
        Owner?.SelectTab(this);
    }

    // Held, a finger is about to carry the tab or open its menu, and either is about the tab picked.
    private void OnHolding(object sender, HoldingEventArgs e)
    {
        if (e.HoldingState == HoldingState.Started && _tap.End(e))
        {
            Pick();
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!ReferenceEquals(e.Pointer, _pressedBy))
        {
            return;
        }

        if (!e.Properties.IsLeftButtonPressed)
        {
            AbandonDrag();
            return;
        }

        if (!_dragging && Owner is { AllowTabDrag: false }) return;

        // Inside a scroll area a finger can scroll, a finger carries a tab only once it has held it: until then its move
        // is a scroll.
        if (!_dragging && PlatformSettings.ExceedsDragThreshold(e.GetPosition(this) - _pressPos, this) &&
            FingerScroll.LetsFingerCarry(e.Pointer, this))
        {
            if (_tap.Take(e.Pointer))
            {
                Pick();
            }

            _dragging = true;
            e.Pointer.Capture(this);
            Owner?.BeginDrag(this, e);
        }

        if (_dragging)
        {
            Owner?.UpdateDrag(this, e);
            e.Handled = true;   // the carried tab's, so a scroll area around the strip does not take the finger
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.ChangedButton != MouseButtons.Left || !ReferenceEquals(e.Pointer, _pressedBy))
        {
            return;
        }

        if (_dragging)
        {
            Owner?.EndDrag(this);
        }
        else if (_tap.End(e))
        {
            Pick();
        }

        AbandonDrag();
    }

    /// <summary>Forget the gesture in progress. Called when the drag ends somewhere OTHER than this tab's button-up -
    /// a tear-off, where the platform's move loop takes the button and the up never arrives here.
    /// <para>Without it these flags stay true for the life of the control: dock the pane back and the first mouse move
    /// over it, with nothing pressed, walks straight into the drag path and tears it out again.</para></summary>
    internal void AbandonDrag()
    {
        _pressedBy = null;
        _dragging = false;
        ReleasePointerCaptures();
    }

    // The system took the finger, or something else the pointer: nobody will tell of a button-up.
    protected override void OnPointerCaptureLost(PointerEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_dragging && ReferenceEquals(e.Pointer, _pressedBy) && !ReferenceEquals(e.Pointer.Captured, this))
        {
            Owner?.CancelDrag(this);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new TabItemAutomationPeer(this);
}
