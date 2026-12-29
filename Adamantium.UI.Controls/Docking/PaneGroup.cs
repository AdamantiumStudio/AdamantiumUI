using System.Linq;
using Adamantium.Navigation;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls.Docking;

/// <summary>
/// An area showing several <see cref="Pane"/>s as tabs - the LEAF of a docking layout. Splits nest; groups never do.
/// <para>A <see cref="TabControl"/> already is this: tabs, reordering along the strip, and tearing a tab off into its
/// own window all work there and were built for exactly this. A group adds only where it sits.</para>
/// </summary>
public class PaneGroup : TabControl, Panels.IPaneMinimum
{
    /// <summary>How small this group may become along one axis: the largest <see cref="Pane.MinSize"/> among its panes,
    /// and never less than its own chrome - an area shorter than that has nothing left to grab or click.</summary>
    public double MinimumExtent(Core.Controls.Orientation orientation)
    {
        var min = MinSizeAppliesAlong(orientation) ? LargestPaneMinimum() : 0;
        min = System.Math.Max(min, StripExtent(orientation));

        // The DOCUMENT area has a floor of its own along both axes: it pays for every tool docked against
        // it, and its panes cannot state this - documents come and go, the center outlives all of them.
        if (Kind == PaneKind.Document && Area is { } area) min = System.Math.Max(min, area.DocumentMinSize);

        return min;
    }

    // A pane's MinSize is its smallest useful size ALONG THE AXIS IT IS DOCKED ON. Letting it answer for both meant the
    // inspector's width forbade the console below from being dragged taller. A center group has no single axis.
    private bool MinSizeAppliesAlong(Core.Controls.Orientation orientation)
    {
        return Zone switch
        {
            DockZone.Left or DockZone.Right => orientation == Core.Controls.Orientation.Horizontal,
            DockZone.Top or DockZone.Bottom => orientation == Core.Controls.Orientation.Vertical,
            _ => true
        };
    }

    private double LargestPaneMinimum()
    {
        var min = 0.0;
        for (var i = 0; i < Items.Count; i++)
        {
            // Authored panes ARE the items; bound ones are reached through their container.
            if (Items[i] is Pane authored) min = System.Math.Max(min, authored.MinSize);
            else if (ItemContainerGenerator.ContainerFromIndex(i) is Pane generated) min = System.Math.Max(min, generated.MinSize);
        }
        return min;
    }

    // What the panel's CHROME needs - measured, not assumed - along the axis it stacks against: the tab strip, plus the
    // caption a tool wears above its body. Measured with the strip alone, a squeezed console got 27px and its caption
    // drew past the bottom of the layout, which looks like a panel sliding off the window.
    private double StripExtent(Core.Controls.Orientation orientation)
    {
        var strip = 0.0;
        if (ItemsHostPanel is { } panel)
        {
            strip = TabStripPlacement is TabStripPlacement.Left or TabStripPlacement.Right
                ? orientation == Core.Controls.Orientation.Horizontal ? panel.DesiredSize.Width : 0
                : orientation == Core.Controls.Orientation.Vertical ? panel.DesiredSize.Height : 0;
        }

        // A caption along the top is a floor on HEIGHT - it sits across the body, not along it.
        if (orientation == Core.Controls.Orientation.Vertical
            && _caption is IMeasurableComponent { Visibility: Visibility.Visible } caption)
        {
            strip += caption.DesiredSize.Height;
        }

        return strip;
    }

    public PaneGroup()
    {
        // A torn-off pane becomes another ROOT of this layout - the area's business, not the application's. Without a
        // handler the strip simply puts the tab back.
        TabTornOff += (_, e) =>
        {
            if (Area is not { } area || e.Container is not Pane pane) return;
            e.Handled = area.TearOff(pane, e);
        };

        SelectionChanged += (_, _) =>
        {

            SyncChrome();
        };

        // Which host holds the body follows the CONTENT as well as the state - the selected pane changes under both.
        PropertyChanged += (_, e) =>
        {
            if (e.Property == SelectedContentProperty || e.Property == SelectedContentTemplateProperty) SyncContentHost();
        };

        // SyncFold too: a rebuild ADDS panes after the state that caused the fold was set, so a pane arriving later
        // never learned it was in a folded strip and went on measuring for a label lying flat (measured: of three tabs,
        // only the last carried the turned footprint and all three drew on top of each other).
        Items.CollectionChanged += (_, _) =>
        {
            SyncChrome();
            SyncFold();
        };

        // While folded down, the only thing left is the tab strip - so a click on it is what shows the panel. Preview, and
        // before selection: the point of the click is "show me this panel", and it should not have to be made twice.
        AddHandler(PointerEvents.PreviewPointerPressedEvent, new PointerPressedEventHandler(OnPreviewDown), handledEventsToo: true);

        // Reached by Tab or an arrow key, it is as much the panel worked in as one touched: the accent goes where the
        // keystrokes now go.
        _focusIn = OnKeyboardFocusIn;
        AddHandler(Keyboard.GotKeyboardFocusEvent, _focusIn, handledEventsToo: true);
    }

    // Only focus that comes the keyboard's way counts - Tab, an arrow, a view shown taking it while the keys are in use.
    // Focus given from code without the ring, or as a window comes back, moves nothing the user chose; focus handed back
    // as an overlay closes is a return: the command picked there may just have activated another pane.
    private void OnKeyboardFocusIn(object sender, KeyboardGotFocusEventArgs e)
    {
        if (e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional && UIContext?.Focus is { IsReturning: false })
            Area?.MakeActive(this);
    }

    // A click on a put-away strip's TAB reveals the panel; only the auto-hide button puts it back. Glancing at a tool and keeping
    // it open are different things, which is why this is three states and not a flag.
    private void OnPreviewDown(object sender, PointerPressedEventArgs e)
    {
        // Touching a panel is what makes it the one being worked in - anywhere in it, tab strip, caption or body.
        Area?.MakeActive(this);

        if (State == PaneGroupState.Collapsed && OnATab(e.OriginalSource as IUIComponent)) Area?.Reveal(this);
    }

    /// <summary>A put-away panel shows the tab picked from its ▾ list, as a press on that tab does.</summary>
    internal override void SelectOverflowRow(int index)
    {
        if (State == PaneGroupState.Collapsed) Area?.Reveal(this);
        base.SelectOverflowRow(index);
    }

    private bool OnATab(IUIComponent source)
    {
        for (var n = source; n != null && !ReferenceEquals(n, this); n = n.VisualParent)
        {
            if (n is Pane) return true;
        }
        return false;
    }

    /// <summary>The panel being worked in - ONE across the whole layout, floating windows included. Only its border is
    /// drawn in the accent, which is the only thing on screen saying where a keystroke or a newly opened pane will go.
    /// <para>Set by the docking area, never authored: which panel is active is a fact about the session.</para></summary>
    public static readonly AdamantiumProperty IsActiveProperty = AdamantiumProperty.Register(
        nameof(IsActive), typeof(bool), typeof(PaneGroup), new PropertyMetadata(false));

    public bool IsActive
    {
        get => GetValue<bool>(IsActiveProperty);
        internal set => SetValue(IsActiveProperty, value);
    }

    // --- Tearing the PANEL off by its caption -----------------------------------------------------------------------
    // A TAB drag moves one pane, a CAPTION drag moves the panel with every pane in it - told apart by where the press
    // landed, not by how many tabs happen to be open.

    private Vector2<double> _captionPress;
    private bool _captionPressed;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Handled || e.ChangedButton != MouseButtons.Left || e.OriginalSource is not IUIComponent source)
        {
            return;
        }

        if (CaptionOf(source) is not { } caption) return;

        _captionPress = e.GetPosition(this);
        _captionPressed = true;

        // Pulled hard, the first move is already past the panel's edge.
        if (e.Pointer.Type != PointerType.Touch)
        {
            e.Pointer.Capture(caption);
        }
    }

    // EITHER caption: the docked one, or the flyout's while the panel is revealed.
    private IInputComponent CaptionOf(IUIComponent source)
    {
        if (_caption != null && IsWithin(source, _caption)) return _caption as IInputComponent;

        return _flyoutCaption is IUIComponent flyout && IsWithin(source, flyout) ? _flyoutCaption : null;
    }

    private void LetGoOfCaption(Pointer pointer)
    {
        _captionPressed = false;
        if (pointer.Captured is IUIComponent held && CaptionOf(held) != null)
        {
            pointer.Capture(null);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_captionPressed)
        {
            return;
        }

        if (!e.Properties.IsLeftButtonPressed)
        {
            LetGoOfCaption(e.Pointer);
            return;
        }

        if (!PlatformSettings.ExceedsDragThreshold(e.GetPosition(this) - _captionPress, this)) return;

        // Crossing the threshold IS the tear-off, as for a tab: the platform's move loop carries it from here.
        LetGoOfCaption(e.Pointer);
        Area?.TearOffGroup(this, Mouse.PointerOf(this).GetScreenPosition());
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_captionPressed && e.ChangedButton == MouseButtons.Left)
        {
            LetGoOfCaption(e.Pointer);
        }
    }

    private static bool IsWithin(IUIComponent node, IUIComponent ancestor)
    {
        for (var n = node; n != null; n = n.VisualParent)
        {
            if (ReferenceEquals(n, ancestor)) return true;
        }
        return false;
    }


    /// <summary>The docking area this group lives in, or null when it is used as a plain tab control.</summary>
    private DockingArea Area
    {
        get
        {
            for (var parent = VisualParent; parent != null; parent = parent.VisualParent)
            {
                if (parent is DockingArea area) return area;
            }
            return null;
        }
    }

    /// <summary>Document group or tool group: a tool wears a caption and keeps its tabs at the bottom, a document wears
    /// tabs on top and nothing else. Taken from WHERE THE GROUP STANDS, not from the panes in it - reading
    /// it off the first pane put a caption with an auto-hide button in the middle of the editing area. The pane's own
    /// <see cref="Pane.Kind"/> is unaffected: that is policy, not looks.</summary>
    public static readonly AdamantiumProperty KindProperty = AdamantiumProperty.Register(nameof(Kind),
        typeof(PaneKind), typeof(PaneGroup), new PropertyMetadata(PaneKind.Document));

    public PaneKind Kind
    {
        get => GetValue<PaneKind>(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>Docked, put away, or being looked at (see <see cref="PaneGroupState"/>). Written in markup,
    /// <see cref="PaneGroupState.Collapsed"/> starts the panel put away; from then on it is set from the layout by
    /// <see cref="DockingArea"/>.</summary>
    public static readonly AdamantiumProperty StateProperty = AdamantiumProperty.Register(nameof(State),
        typeof(PaneGroupState), typeof(PaneGroup),
        new PropertyMetadata(PaneGroupState.Docked, PropertyMetadataOptions.AffectsMeasure, OnFoldChanged));

    public PaneGroupState State
    {
        get => GetValue<PaneGroupState>(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>Whether the panel is folded to its strip - true in BOTH folded states: a revealed panel keeps its
    /// strip against the edge exactly as a put-away one does. Folded here so a style needs one plain trigger.</summary>
    public static readonly AdamantiumProperty IsFoldedProperty = AdamantiumProperty.Register(nameof(IsFolded),
        typeof(bool), typeof(PaneGroup), new PropertyMetadata(false));

    public bool IsFolded
    {
        get => GetValue<bool>(IsFoldedProperty);
        private set => SetValue(IsFoldedProperty, value);
    }

    /// <summary>Whether this group is the WHOLE of a floating window. Such a panel wears no caption: the title bar
    /// already names it, and an auto-hide button there would have no edge to fold against. Dock a second panel into that window and
    /// it stops being the whole of it - the captions are then what tell the two apart.</summary>
    public static readonly AdamantiumProperty IsFloatingRootProperty = AdamantiumProperty.Register(
        nameof(IsFloatingRoot), typeof(bool), typeof(PaneGroup),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsMeasure, OnFloatingRootChanged));

    // Being the whole of a window (or ceasing to be) decides whether the strip is drawn at all - and it changes without
    // the panes changing, when something else is docked into that window beside this panel.
    private static void OnFloatingRootChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
        => (a as PaneGroup)?.SyncChrome();

    public bool IsFloatingRoot
    {
        get => GetValue<bool>(IsFloatingRootProperty);
        set => SetValue(IsFloatingRootProperty, value);
    }

    /// <summary>Which side of the layout this group sits against, or <see cref="DockZone.None"/> in the middle. Pushed
    /// from the model on every rebuild, because it is read from where the group actually IS - the authored
    /// <see cref="Zone"/> only says where it started.</summary>
    public static readonly AdamantiumProperty EdgeProperty = AdamantiumProperty.Register(nameof(Edge),
        typeof(DockZone), typeof(PaneGroup),
        new PropertyMetadata(DockZone.None, PropertyMetadataOptions.AffectsMeasure, OnFoldChanged));

    public DockZone Edge
    {
        get => GetValue<DockZone>(EdgeProperty);
        set => SetValue(EdgeProperty, value);
    }

    private static void OnFoldChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
        => (a as PaneGroup)?.SyncFold();

    // How the tabs are turned follows from two things and nothing else: whether the group is folded down, and which
    // edge it is folded against. A panel collapsed on a SIDE is a narrow column - its labels lie on their side and face
    // out of it - while one collapsed at the top or bottom is already a wide band and needs nothing done to it.
    private void SyncFold()
    {
        // The base ctor seeds every property with its default and fires the changed callback, so this can run before
        // ItemsControl's ctor has made the collection. Nothing to fold yet.
        if (Items == null) return;

        IsFolded = State != PaneGroupState.Docked;

        // PUT AWAY means nothing is showing, so nothing is selected: the strip is a row of buttons and a highlighted one
        // would claim a panel is open when none is. A TabControl otherwise insists on a selection and hands it to the first
        // tab, which is how the highlight jumped to "Inspector" the moment the panel folded. Revealing selects the tab that
        // was pressed; docking it back restores a normal strip, which picks one again by itself.
        RequiresSelection = State != PaneGroupState.Collapsed;
        if (State == PaneGroupState.Collapsed) SelectedIndex = -1;

        SyncContentHost();

        var rotation = IsFolded
            ? Edge switch
            {
                DockZone.Left => PaneLabelRotation.Left,
                DockZone.Right => PaneLabelRotation.Right,
                _ => PaneLabelRotation.None
            }
            : PaneLabelRotation.None;

        foreach (var pane in Items.OfType<Pane>())
        {
            pane.LabelRotation = rotation;
        }

        // The flyout follows the state from here, not a template trigger, and last, after everything that must happen anyway.
        if (_flyout != null)
        {
            _flyout.IsOpen = State == PaneGroupState.Revealed;
        }

        // Which way the tabs QUEUE is the theme's to say (a trigger on IsFolded + Edge). Writing ItemsPanel from here
        // would set it LOCALLY, which outranks the theme and never gives it back - and an ItemsPanel written twice is
        // what throws the live strip away and builds another.
    }

    /// <summary>How far a revealed panel's flyout reaches across its edge, in pixels, from
    /// <see cref="PaneGroupNode.RestoreLength"/>. The flyout draws over its neighbors.</summary>
    public static readonly AdamantiumProperty RevealExtentProperty = AdamantiumProperty.Register(nameof(RevealExtent),
        typeof(double), typeof(PaneGroup), new PropertyMetadata(240.0));

    public double RevealExtent
    {
        get => GetValue<double>(RevealExtentProperty);
        set => SetValue(RevealExtentProperty, value);
    }

    // Where the active pane's content is hosted: exactly one of body and flyout holds it, since an element has one parent.

    public static readonly AdamantiumProperty DockedContentProperty = AdamantiumProperty.Register(nameof(DockedContent),
        typeof(object), typeof(PaneGroup), new PropertyMetadata(null));

    /// <summary>The active pane's content while the panel is DOCKED (or put away, where nothing shows it) - null while it
    /// is revealed, because the flyout has it then.</summary>
    public object DockedContent
    {
        get => GetValue(DockedContentProperty);
        private set => SetValue(DockedContentProperty, value);
    }

    public static readonly AdamantiumProperty FlyoutContentProperty = AdamantiumProperty.Register(nameof(FlyoutContent),
        typeof(object), typeof(PaneGroup), new PropertyMetadata(null));

    /// <summary>The active pane's content while the panel is REVEALED, and null at every other time.</summary>
    public object FlyoutContent
    {
        get => GetValue(FlyoutContentProperty);
        private set => SetValue(FlyoutContentProperty, value);
    }

    // Each host's template goes with its content: the host without the body has no page to build either.

    public static readonly AdamantiumProperty DockedContentTemplateProperty = AdamantiumProperty.Register(
        nameof(DockedContentTemplate), typeof(DataTemplate), typeof(PaneGroup), new PropertyMetadata(null));

    /// <summary>The active pane's template while the panel is docked, null while it is revealed.</summary>
    public DataTemplate DockedContentTemplate
    {
        get => GetValue<DataTemplate>(DockedContentTemplateProperty);
        private set => SetValue(DockedContentTemplateProperty, value);
    }

    public static readonly AdamantiumProperty FlyoutContentTemplateProperty = AdamantiumProperty.Register(
        nameof(FlyoutContentTemplate), typeof(DataTemplate), typeof(PaneGroup), new PropertyMetadata(null));

    /// <summary>The active pane's template while the panel is revealed, null at every other time.</summary>
    public DataTemplate FlyoutContentTemplate
    {
        get => GetValue<DataTemplate>(FlyoutContentTemplateProperty);
        private set => SetValue(FlyoutContentTemplateProperty, value);
    }

    private void SyncContentHost()
    {
        var revealed = State == PaneGroupState.Revealed;

        // The old host is emptied BEFORE the new one is filled: the other order gives the content two parents for as
        // long as it takes the next line to run.
        if (revealed)
        {
            DockedContent = null;
            DockedContentTemplate = null;
            FlyoutContentTemplate = SelectedContentTemplate;
            FlyoutContent = SelectedContent;
        }
        else
        {
            FlyoutContent = null;
            FlyoutContentTemplate = null;
            DockedContentTemplate = SelectedContentTemplate;
            DockedContent = SelectedContent;
        }
    }

    /// <summary>How long the flyout runs ALONG its edge - the length of the EDGE, not of this strip. A strip is as long
    /// as its own few tab captions; the panel behind it is a panel. Pushed by the docking area, which is what knows how
    /// long an edge is.</summary>
    public static readonly AdamantiumProperty RevealLengthProperty = AdamantiumProperty.Register(nameof(RevealLength),
        typeof(double), typeof(PaneGroup), new PropertyMetadata(0.0));

    public double RevealLength
    {
        get => GetValue<double>(RevealLengthProperty);
        set => SetValue(RevealLengthProperty, value);
    }

    /// <summary>Where the flyout sits relative to the strip's top-left corner, in pixels; the named placements would center
    /// it on the strip.</summary>
    public static readonly AdamantiumProperty RevealOffsetXProperty = AdamantiumProperty.Register(nameof(RevealOffsetX),
        typeof(double), typeof(PaneGroup), new PropertyMetadata(0.0));

    public double RevealOffsetX
    {
        get => GetValue<double>(RevealOffsetXProperty);
        set => SetValue(RevealOffsetXProperty, value);
    }

    public static readonly AdamantiumProperty RevealOffsetYProperty = AdamantiumProperty.Register(nameof(RevealOffsetY),
        typeof(double), typeof(PaneGroup), new PropertyMetadata(0.0));

    public double RevealOffsetY
    {
        get => GetValue<double>(RevealOffsetYProperty);
        set => SetValue(RevealOffsetYProperty, value);
    }

    /// <summary>What the header shows: the active pane's own header. One title, not a list - the tabs below already say
    /// what else is here.</summary>
    public static readonly AdamantiumProperty TitleProperty = AdamantiumProperty.Register(nameof(Title),
        typeof(object), typeof(PaneGroup), new PropertyMetadata(null));

    public object Title
    {
        get => GetValue(TitleProperty);
        private set => SetValue(TitleProperty, value);
    }

    // What the caption says, derived from the panes - so nothing has to remember to update it and it cannot disagree with
    // what is actually in the group. Kind is NOT here: it comes from where the group stands (see KindProperty).
    private void SyncChrome()
    {
        // A property callback can fire while the control is still being CONSTRUCTED - default values are applied before
        // the items collection exists - so there is nothing to describe yet. The rebuild that fills the group calls
        // this again.
        if (Items == null) return;

        var first = Items.OfType<Pane>().FirstOrDefault();
        FollowTitleOf(SelectedItem as Pane ?? first);
        Title = _titled?.Header ?? first?.Header;

        // A window showing ONE panel has nothing to choose between, and a strip of one tab is a row of buttons that all
        // do what is already done - it only takes room away from the thing being looked at. The window's title bar
        // names it instead. Drop a second panel in and the strip comes back, because then there is a choice to make.
        // NO tabs at all is the emptied document area, which holds its place without drawing a bar of nothing.
        ShowTabStrip = Items.Count > 0 && (!IsFloatingRoot || Items.Count > 1);
    }

    // The pane the caption is named after: renamed, or its words said in another language, it renames the caption.
    private Pane _titled;

    private void FollowTitleOf(Pane pane)
    {
        if (ReferenceEquals(pane, _titled)) return;

        if (_titled != null) _titled.PropertyChanged -= OnTitledPaneChanged;
        _titled = pane;
        if (_titled != null) _titled.PropertyChanged += OnTitledPaneChanged;
    }

    private void OnTitledPaneChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property == TabItem.HeaderProperty) SyncChrome();
    }

    // A pane outliving its group - held by id, moved to another - must not keep the group it left alive.
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        FollowTitleOf(null);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SyncChrome();
    }

    private ButtonBase _autoHideButton;
    private ButtonBase _closeButton;
    private ButtonBase _flyoutAutoHideButton;
    private ButtonBase _flyoutCloseButton;
    private Popup _flyout;
    // The revealed panel's body, in the window's popup layer: the focus coming into it reaches the panel from there.
    private IObservableComponent _flyoutBody;
    private readonly KeyboardGotFocusEventHandler _focusIn;

    /// <summary>The flyout light-dismissed itself, so the revealed panel is put away. The popup's local IsOpen is cleared so
    /// the template trigger can reveal it again.</summary>
    private void OnFlyoutPropertyChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property != Popup.IsOpenProperty || _flyout is not { IsOpen: false }) return;
        if (State != PaneGroupState.Revealed) return;

        // Just put it away: the state is what drives IsOpen (see SyncFold), so nothing here has to undo the popup's own
        // write - putting the panel away is the whole answer.
        Area?.Hide(this);
    }

    /// <summary>The caption, which is what the panel is dragged by. A PART because the gesture needs to know where it
    /// is: a press anywhere else in the group belongs to a tab or to the body.</summary>
    private IUIComponent _caption;

    /// <summary>The flyout's caption - the only one a REVEALED panel has on screen, and therefore the one it is dragged
    /// by in that state.</summary>
    private IInputComponent _flyoutCaption;

    private PointerPressedEventHandler _captionDown;
    private PointerEventHandler _captionMove;
    private PointerReleasedEventHandler _captionUp;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        // A tool group's header carries the two verbs that only apply to a tool. Re-found on every template application
        // and unsubscribed first: a placement change swaps the whole template, and a handler left on a discarded button
        // is a click that goes nowhere anyone can see.
        if (_autoHideButton != null) _autoHideButton.Click -= OnAutoHideClicked;
        if (_closeButton != null) _closeButton.Click -= OnCloseClicked;
        if (_flyoutAutoHideButton != null) _flyoutAutoHideButton.Click -= OnAutoHideClicked;
        if (_flyoutCloseButton != null) _flyoutCloseButton.Click -= OnCloseClicked;

        _autoHideButton = GetTemplateChild("PART_AutoHideButton") as ButtonBase;
        _closeButton = GetTemplateChild("PART_CloseButton") as ButtonBase;
        _caption = GetTemplateChild("PART_Header") as IUIComponent;

        // The flyout's caption drags the panel too - while a panel is revealed that is the ONLY caption it has on
        // screen, so without this a revealed panel could not be taken anywhere. Handlers go on the element itself
        // rather than relying on the press reaching this control: the flyout lives in the window's popup layer, not
        // under this group, so nothing bubbles from it to here.
        if (_flyoutCaption != null)
        {
            _flyoutCaption.RemoveHandler(PointerEvents.PointerPressedEvent, _captionDown);
            _flyoutCaption.RemoveHandler(PointerEvents.PointerMovedEvent, _captionMove);
            _flyoutCaption.RemoveHandler(PointerEvents.PointerReleasedEvent, _captionUp);
        }

        _flyoutCaption = GetTemplateChild("PART_FlyoutHeader") as IInputComponent;

        if (_flyoutCaption != null)
        {
            _captionDown ??= (_, e) => OnPointerPressed(e);
            _captionMove ??= (_, e) => OnPointerMoved(e);
            _captionUp ??= (_, e) => OnPointerReleased(e);

            _flyoutCaption.AddHandler(PointerEvents.PointerPressedEvent, _captionDown);
            _flyoutCaption.AddHandler(PointerEvents.PointerMovedEvent, _captionMove);
            _flyoutCaption.AddHandler(PointerEvents.PointerReleasedEvent, _captionUp);
        }

        // The flyout carries its own pair of them: while a panel is revealed its docked caption is not on screen, and a
        // flyout you cannot dock back is a panel you can only look at.
        _flyoutAutoHideButton = GetTemplateChild("PART_FlyoutAutoHideButton") as ButtonBase;
        _flyoutCloseButton = GetTemplateChild("PART_FlyoutCloseButton") as ButtonBase;

        if (_flyout != null)
        {
            _flyout.PropertyChanged -= OnFlyoutPropertyChanged;
        }

        _flyoutBody?.RemoveHandler(Keyboard.GotKeyboardFocusEvent, _focusIn);
        _flyout = GetTemplateChild("PART_RevealFlyout") as Popup;
        _flyoutBody = _flyout?.Child as IObservableComponent;
        _flyoutBody?.AddHandler(Keyboard.GotKeyboardFocusEvent, _focusIn, handledEventsToo: true);

        if (_flyout != null)
        {
            _flyout.PropertyChanged += OnFlyoutPropertyChanged;
        }

        if (_autoHideButton != null) _autoHideButton.Click += OnAutoHideClicked;
        if (_closeButton != null) _closeButton.Click += OnCloseClicked;
        if (_flyoutAutoHideButton != null) _flyoutAutoHideButton.Click += OnAutoHideClicked;
        if (_flyoutCloseButton != null) _flyoutCloseButton.Click += OnCloseClicked;

        SyncChrome();
    }

    /// <summary>Let the template's parts go when the template does - see ScrollBar.OnRemoveTemplate. The guarded
    /// unhooks at the top of OnApplyTemplate cover a template that is REPLACED; this covers one that is dropped.</summary>
    public override void OnRemoveTemplate()
    {
        base.OnRemoveTemplate();
        if (_flyout != null) _flyout.PropertyChanged -= OnFlyoutPropertyChanged;
        _flyoutBody?.RemoveHandler(Keyboard.GotKeyboardFocusEvent, _focusIn);
        _flyoutBody = null;
        if (_autoHideButton != null) _autoHideButton.Click -= OnAutoHideClicked;
        if (_closeButton != null) _closeButton.Click -= OnCloseClicked;
        if (_flyoutAutoHideButton != null) _flyoutAutoHideButton.Click -= OnAutoHideClicked;
        if (_flyoutCloseButton != null) _flyoutCloseButton.Click -= OnCloseClicked;
        _flyout = null;
        _autoHideButton = null;
        _closeButton = null;
        _flyoutAutoHideButton = null;
        _flyoutCloseButton = null;
    }

    /// <summary>Auto-hide: folds a docked group to its edge's strip, or brings a folded one back. Not "pin", which belongs to a
    /// tab (<see cref="TabItem.IsPinned"/>).</summary>
    private void OnAutoHideClicked(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        Area?.ToggleAutoHide(this);
    }

    /// <summary>Close: the ACTIVE pane goes, not the group - the group is only where it was sitting, and it disappears
    /// by itself once its last pane has gone.</summary>
    private void OnCloseClicked(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (SelectedItem is Pane pane) RequestClose(pane);
    }

    /// <summary>In a docking area the LAYOUT is the truth and this strip is a view of it, so a close goes through the
    /// model and the tabs follow on the next rebuild. What closing MEANS also differs by pane: a document goes, a tool is
    /// put away and can be brought back. Used as a plain tab control (no area above it), it behaves as one.</summary>
    protected override bool RemoveOnClose(TabItem tab, int index)
    {
        if (Area is not { } area || tab is not Pane pane) return true;

        // Started and not awaited on purpose: a click is not something anyone awaits, and the application may put a
        // dialog on screen before answering. The tab stays where it is until the close actually goes through - the
        // strip is a view of the layout, so it follows the model rather than jumping ahead of it.
        _ = area.ClosePaneAsync(pane);
        return false;
    }

    /// <summary>Where the AUTHOR put this group. This is the whole vocabulary of markup - a zone, not a share of a
    /// split the author cannot see. <see cref="DockingArea"/> builds the split tree from these.</summary>
    public static readonly AdamantiumProperty ZoneProperty = AdamantiumProperty.Register(nameof(Zone),
        typeof(DockZone), typeof(PaneGroup), new PropertyMetadata(DockZone.Center));

    /// <summary>Starting size in PIXELS along the zone's axis, or NaN. A hint for the first layout only: the author
    /// says "the inspector starts about 220 wide" without knowing the window size, and the first arrange turns it into
    /// a fraction. After that the fraction is the truth - a pixel number would be a lie the moment a divider moves.</summary>
    public static readonly AdamantiumProperty SizeProperty = AdamantiumProperty.Register(nameof(Size),
        typeof(double), typeof(PaneGroup), new PropertyMetadata(double.NaN));

    public DockZone Zone
    {
        get => GetValue<DockZone>(ZoneProperty);
        set => SetValue(ZoneProperty, value);
    }

    public double Size
    {
        get => GetValue<double>(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new PaneGroupAutomationPeer(this);
}
