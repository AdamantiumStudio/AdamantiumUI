using System;
using System.Collections;
using Adamantium.MVVM;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>A button that drops two lists, each choosing one of its items apart from the other: a primary and a secondary
/// choice of one thing, as a view's sorting and grouping. Each list has a header, an item template and, where it may
/// choose nothing, a row of its own above it that chooses null. The chosen items are two-way.</summary>
public class DualSelector : Control
{
    public static readonly AdamantiumProperty ContentProperty = AdamantiumProperty.Register(nameof(Content),
        typeof(object), typeof(DualSelector), new PropertyMetadata(null));

    public static readonly AdamantiumProperty ContentTemplateProperty = AdamantiumProperty.Register(nameof(ContentTemplate),
        typeof(DataTemplate), typeof(DualSelector), new PropertyMetadata(null));

    public static readonly AdamantiumProperty IsDropDownOpenProperty = AdamantiumProperty.Register(nameof(IsDropDownOpen),
        typeof(bool), typeof(DualSelector),
        new PropertyMetadata(false, PropertyMetadataOptions.BindsTwoWayByDefault, OnIsDropDownOpenChanged));

    public static readonly AdamantiumProperty MaxDropDownHeightProperty = AdamantiumProperty.Register(
        nameof(MaxDropDownHeight), typeof(double), typeof(DualSelector), new PropertyMetadata(400.0));

    public static readonly AdamantiumProperty BackgroundPointerOverProperty = AdamantiumProperty.Register(
        nameof(BackgroundPointerOver), typeof(Brush), typeof(DualSelector), new PropertyMetadata(default(Brush)));

    public static readonly AdamantiumProperty BackgroundPressedProperty = AdamantiumProperty.Register(
        nameof(BackgroundPressed), typeof(Brush), typeof(DualSelector), new PropertyMetadata(default(Brush)));

    public static readonly AdamantiumProperty PrimaryItemsSourceProperty = AdamantiumProperty.Register(
        nameof(PrimaryItemsSource), typeof(IEnumerable), typeof(DualSelector), new PropertyMetadata(null));

    public static readonly AdamantiumProperty PrimarySelectedItemProperty = AdamantiumProperty.Register(
        nameof(PrimarySelectedItem), typeof(object), typeof(DualSelector),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly AdamantiumProperty PrimaryHeaderProperty = AdamantiumProperty.Register(nameof(PrimaryHeader),
        typeof(object), typeof(DualSelector), new PropertyMetadata(null));

    public static readonly AdamantiumProperty PrimaryItemTemplateProperty = AdamantiumProperty.Register(
        nameof(PrimaryItemTemplate), typeof(DataTemplate), typeof(DualSelector), new PropertyMetadata(null));

    public static readonly AdamantiumProperty PrimaryNoneContentProperty = AdamantiumProperty.Register(
        nameof(PrimaryNoneContent), typeof(object), typeof(DualSelector), new PropertyMetadata(null));

    public static readonly AdamantiumProperty SecondaryItemsSourceProperty = AdamantiumProperty.Register(
        nameof(SecondaryItemsSource), typeof(IEnumerable), typeof(DualSelector), new PropertyMetadata(null));

    public static readonly AdamantiumProperty SecondarySelectedItemProperty = AdamantiumProperty.Register(
        nameof(SecondarySelectedItem), typeof(object), typeof(DualSelector),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly AdamantiumProperty SecondaryHeaderProperty = AdamantiumProperty.Register(nameof(SecondaryHeader),
        typeof(object), typeof(DualSelector), new PropertyMetadata(null));

    public static readonly AdamantiumProperty SecondaryItemTemplateProperty = AdamantiumProperty.Register(
        nameof(SecondaryItemTemplate), typeof(DataTemplate), typeof(DualSelector), new PropertyMetadata(null));

    public static readonly AdamantiumProperty SecondaryNoneContentProperty = AdamantiumProperty.Register(
        nameof(SecondaryNoneContent), typeof(object), typeof(DualSelector), new PropertyMetadata(null));

    public static readonly AdamantiumProperty ClearPrimarySelectionCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(ClearPrimarySelectionCommand), typeof(AdamantiumCommand), typeof(DualSelector), new PropertyMetadata(null));

    public static readonly AdamantiumProperty ClearSecondarySelectionCommandProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(ClearSecondarySelectionCommand), typeof(AdamantiumCommand), typeof(DualSelector), new PropertyMetadata(null));

    private const InputModifiers Alt = InputModifiers.LeftAlt | InputModifiers.RightAlt;

    private Popup _popup;

    static DualSelector()
    {
        FocusableProperty.OverrideMetadata(typeof(DualSelector), new PropertyMetadata(true));
    }

    public DualSelector()
    {
        SetReadOnlyValue(ClearPrimarySelectionCommandProperty,
            new AdamantiumCommand(() => SetCurrentValue(PrimarySelectedItemProperty, null)));
        SetReadOnlyValue(ClearSecondarySelectionCommandProperty,
            new AdamantiumCommand(() => SetCurrentValue(SecondarySelectedItemProperty, null)));
    }

    /// <summary>What the button shows.</summary>
    public object Content
    {
        get => GetValue(ContentProperty);
        set => SetValue(ContentProperty, value);
    }

    public DataTemplate ContentTemplate
    {
        get => GetValue<DataTemplate>(ContentTemplateProperty);
        set => SetValue(ContentTemplateProperty, value);
    }

    /// <summary>Whether the lists are open. A press on the button, Enter, Space, Alt+Down and F4 open them; Escape, F4,
    /// Alt+Up and a press anywhere else close them. A pick leaves them open for the other list. Asked to open while
    /// disabled, they open once it is enabled; disabled, it closes them.</summary>
    public bool IsDropDownOpen
    {
        get => GetValue<bool>(IsDropDownOpenProperty);
        set => SetValue(IsDropDownOpenProperty, value);
    }

    /// <summary>The tallest the lists grow before they scroll; 400 by default.</summary>
    public double MaxDropDownHeight
    {
        get => GetValue<double>(MaxDropDownHeightProperty);
        set => SetValue(MaxDropDownHeightProperty, value);
    }

    public Brush BackgroundPointerOver
    {
        get => GetValue<Brush>(BackgroundPointerOverProperty);
        set => SetValue(BackgroundPointerOverProperty, value);
    }

    public Brush BackgroundPressed
    {
        get => GetValue<Brush>(BackgroundPressedProperty);
        set => SetValue(BackgroundPressedProperty, value);
    }

    /// <summary>The items of the first list.</summary>
    public IEnumerable PrimaryItemsSource
    {
        get => GetValue<IEnumerable>(PrimaryItemsSourceProperty);
        set => SetValue(PrimaryItemsSourceProperty, value);
    }

    /// <summary>The item chosen in the first list; null where none is.</summary>
    public object PrimarySelectedItem
    {
        get => GetValue(PrimarySelectedItemProperty);
        set => SetValue(PrimarySelectedItemProperty, value);
    }

    /// <summary>What stands above the first list; none where null.</summary>
    public object PrimaryHeader
    {
        get => GetValue(PrimaryHeaderProperty);
        set => SetValue(PrimaryHeaderProperty, value);
    }

    public DataTemplate PrimaryItemTemplate
    {
        get => GetValue<DataTemplate>(PrimaryItemTemplateProperty);
        set => SetValue(PrimaryItemTemplateProperty, value);
    }

    /// <summary>What the row choosing nothing in the first list says; no such row where null.</summary>
    public object PrimaryNoneContent
    {
        get => GetValue(PrimaryNoneContentProperty);
        set => SetValue(PrimaryNoneContentProperty, value);
    }

    /// <summary>The items of the second list.</summary>
    public IEnumerable SecondaryItemsSource
    {
        get => GetValue<IEnumerable>(SecondaryItemsSourceProperty);
        set => SetValue(SecondaryItemsSourceProperty, value);
    }

    /// <summary>The item chosen in the second list; null where none is.</summary>
    public object SecondarySelectedItem
    {
        get => GetValue(SecondarySelectedItemProperty);
        set => SetValue(SecondarySelectedItemProperty, value);
    }

    /// <summary>What stands above the second list; none where null.</summary>
    public object SecondaryHeader
    {
        get => GetValue(SecondaryHeaderProperty);
        set => SetValue(SecondaryHeaderProperty, value);
    }

    public DataTemplate SecondaryItemTemplate
    {
        get => GetValue<DataTemplate>(SecondaryItemTemplateProperty);
        set => SetValue(SecondaryItemTemplateProperty, value);
    }

    /// <summary>What the row choosing nothing in the second list says; no such row where null.</summary>
    public object SecondaryNoneContent
    {
        get => GetValue(SecondaryNoneContentProperty);
        set => SetValue(SecondaryNoneContentProperty, value);
    }

    /// <summary>Chooses nothing in the first list: what its row of <see cref="PrimaryNoneContent"/> runs.</summary>
    public AdamantiumCommand ClearPrimarySelectionCommand => GetValue<AdamantiumCommand>(ClearPrimarySelectionCommandProperty);

    /// <summary>Chooses nothing in the second list: what its row of <see cref="SecondaryNoneContent"/> runs.</summary>
    public AdamantiumCommand ClearSecondarySelectionCommand =>
        GetValue<AdamantiumCommand>(ClearSecondarySelectionCommandProperty);

    /// <summary>The template's lists while they are open; null while closed.</summary>
    internal IUIComponent OpenContent => _popup is { IsOpen: true, Child: var shown } ? shown : null;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _popup = GetTemplateChild("PART_Popup") as Popup;
        if (_popup != null)
        {
            // The lists bind to this control with a plain {Binding}: popup content is out of reach of {Ancestor}.
            _popup.DataContext = this;
            _popup.PlacementTarget = this;
            _popup.KeepOpen = false;
            _popup.IgnoreTargetPress = true;
            _popup.Closed -= OnPopupClosed;
            _popup.Closed += OnPopupClosed;
            _popup.ContentBuilt -= OnPopupContentBuilt;
            _popup.ContentBuilt += OnPopupContentBuilt;
            _popup.IsOpen = IsDropDownOpen && IsEnabled;
        }
    }

    public override void OnRemoveTemplate()
    {
        base.OnRemoveTemplate();
        if (_popup != null)
        {
            _popup.Closed -= OnPopupClosed;
            _popup.ContentBuilt -= OnPopupContentBuilt;
        }

        _popup = null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsEnabled || e.ChangedButton != MouseButtons.Left || e.Handled)
        {
            return;
        }

        e.Handled = true;
        Focus();
        Open(!IsDropDownOpen);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !IsEnabled || IsDropDownOpen)
        {
            return;
        }

        if (e.Key is Key.F4 or Key.Enter or Key.Space || e.Key == Key.DownArrow && (e.Modifiers & Alt) != 0)
        {
            if (!e.IsRepeated)
                Open(true);
            e.Handled = true;
        }
    }

    protected override void OnPropertyChanged(AdamantiumPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property != IsEnabledProperty || !IsDropDownOpen)
            return;

        if (Equals(e.NewValue, false))
            Open(false);
        else if (_popup != null)
            _popup.IsOpen = true;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new DualSelectorAutomationPeer(this);

    private void Open(bool open) => SetCurrentValue(IsDropDownOpenProperty, open);

    // Opened, the keyboard goes to the first list: the arrows choose in it, Tab goes on to the second. Its keys go to the
    // lists, not to the button, so the card closes on F4 and Alt+Up itself.
    private void OnPopupContentBuilt(object sender, EventArgs e)
    {
        var popup = (Popup)sender;
        popup.InitialFocus = null;
        if (popup.FindContentChild("PART_PrimaryList") is InputUIComponent list)
        {
            // In a scroll viewer the list joins the tree a pass after the content is built: it is focused once it has.
            if (list.RootVisual != null)
                popup.InitialFocus = list;
            else
                list.AttachedToVisualTreeEvent += OnPrimaryListAttached;
        }

        // Before the lists see them: a list takes Up for itself, and Alt+Up would choose the row above.
        if (popup.Child is InputUIComponent content)
            content.AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(OnListsKeyDown));
    }

    private void OnPrimaryListAttached(object sender, VisualTreeAttachmentEventArgs e)
    {
        var list = (InputUIComponent)sender;
        list.AttachedToVisualTreeEvent -= OnPrimaryListAttached;
        if (_popup != null)
            _popup.InitialFocus = list;
    }

    private void OnListsKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.F4 && !(e.Key == Key.UpArrow && (e.Modifiers & Alt) != 0))
            return;

        if (!e.IsRepeated)
            Open(false);
        e.Handled = true;
    }

    // Dismissed by a press elsewhere or Escape: the button shows it, and its next press opens again.
    private void OnPopupClosed(object sender, EventArgs e) => Open(false);

    private static void OnIsDropDownOpenChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var selector = (DualSelector)a;
        var open = (bool)e.NewValue;
        if (selector._popup != null)
            selector._popup.IsOpen = open && selector.IsEnabled;
        AutomationEvents.RaiseExpandCollapse(selector, open);
    }
}
