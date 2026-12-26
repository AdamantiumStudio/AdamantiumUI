using System.Collections;
using System.Collections.Specialized;
using System.Linq;
using System.Runtime.CompilerServices;
using Adamantium.Core.Collections;
using Adamantium.Localization;
using Adamantium.UI.Controls.Generators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>Presents <see cref="Items"/> or <see cref="ItemsSource"/> as templated containers laid out by
/// <see cref="ItemsPanel"/>. The template must contain an <see cref="ItemsPresenter"/> named <c>PART_ItemsPresenter</c>.</summary>
public partial class ItemsControl : Control, IContainer, IKeyboardEntry, IItemsOwner
{
    private static readonly ConditionalWeakTable<IUIComponent, ItemsControl> AuthoredIn = new();
    private static readonly ConditionalWeakTable<IUIComponent, object> Refused = new();

    private readonly ConditionalWeakTable<IUIComponent, object> _taken = new();
    private readonly Dictionary<IUIComponent, FundamentalUIComponent> _heldItems = [];
    private FundamentalUIComponent _containersHeldBy;
    private ItemsPresenter _presenter;
    private bool _ringWasVisible;
    // The index a scroll was asked to before the list could make it, or -1.
    private int _pendingScroll = -1;
    private DataTemplate _memberTemplate;
    private Func<object, object> _readMember;

    public static readonly AdamantiumProperty ItemsSourceProperty = AdamantiumProperty.Register(nameof(ItemsSource),
        typeof(IEnumerable), typeof(ItemsControl), new PropertyMetadata(null, OnItemsSourceChanged));

    public static readonly AdamantiumProperty ItemTemplateProperty = AdamantiumProperty.Register(nameof(ItemTemplate),
        typeof(DataTemplate), typeof(ItemsControl),
        new PropertyMetadata(null, OnItemTemplateChanged, CoerceItemTemplate));

    public static readonly AdamantiumProperty DisplayMemberPathProperty = AdamantiumProperty.Register(
        nameof(DisplayMemberPath), typeof(string), typeof(ItemsControl),
        new PropertyMetadata(null, OnDisplayMemberPathChanged));

    public static readonly AdamantiumProperty ItemTemplateSelectorProperty = AdamantiumProperty.Register(nameof(ItemTemplateSelector),
        typeof(DataTemplateSelector), typeof(ItemsControl), new PropertyMetadata(null, OnItemTemplateChanged));

    /// <summary>Visual shown in a virtualized slot whose real item hasn't been (re)bound yet this frame (a fast fling or a
    /// big fill exceeds the per-frame bind budget). One card is built and drawn at every such slot; its DataContext is
    /// the list's, since it stands for items that are not there yet. Null shows no skeleton.</summary>
    public static readonly AdamantiumProperty ItemSkeletonTemplateProperty = AdamantiumProperty.Register(nameof(ItemSkeletonTemplate),
        typeof(DataTemplate), typeof(ItemsControl), new PropertyMetadata(null));

    /// <summary>True while the panel shows skeleton placeholders for binds deferred past the frame budget, or held
    /// (VirtualizingPanel.HoldSkeletons).</summary>
    public static readonly AdamantiumProperty IsLoadingItemsProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(IsLoadingItems), typeof(bool), typeof(ItemsControl), new PropertyMetadata(false));

    public static readonly AdamantiumProperty ItemContainerStyleProperty = AdamantiumProperty.Register(nameof(ItemContainerStyle),
        typeof(Style), typeof(ItemsControl), new PropertyMetadata(null, OnRegenerateContainers));

    public static readonly AdamantiumProperty ItemsPanelProperty = AdamantiumProperty.Register(nameof(ItemsPanel),
        typeof(ItemsPanelTemplate), typeof(ItemsControl), new PropertyMetadata(null, OnItemsPanelChanged));

    public ItemsControl()
    {
        Items = new ItemCollection(() => Dispatcher);
        Items.CollectionChanged += OnItemsCollectionChanged;
        ItemContainerGenerator = new ItemContainerGenerator(this);
        GroupHeaderGenerator = new GroupHeaderGenerator(this);
        GroupStyle = [];
        GroupStyle.CollectionChanged += OnGroupStyleChanged;
    }

    private IReadOnlyList<GroupHeaderPlace> _groupHeaderPlaces = [];
    private readonly List<string> _placePaths = [];
    private readonly HashSet<string> _collapsedGroups = new(StringComparer.Ordinal);
    private bool _groupsStale = true;

    // A group's path: the names of the groups it is in and its own, outermost first - what keeps a group folded when the
    // groups are made again after a change of the items.
    private const char PathSeparator = '\u001F';
    private const string NoName = "\u001E";

    /// <summary>How the groups of a grouped <see cref="ItemsSource"/> (a <see cref="Core.Collections.CollectionView"/> with
    /// group descriptions) are shown: one per level, the first the outermost. Empty shows no groups - the items alone.
    /// </summary>
    public TrackingCollection<GroupStyle> GroupStyle { get; }

    /// <summary>Where the headers of the source's groups stand among the items, in order; empty when nothing groups them
    /// or <see cref="GroupStyle"/> is empty. The panel lays a header out as a row of its own before its item.</summary>
    public IReadOnlyList<GroupHeaderPlace> GroupHeaderPlaces
    {
        get
        {
            if (_groupsStale)
            {
                _groupsStale = false;
                _groupHeaderPlaces = PlacesOfHeaders();
                GroupHeaderGenerator.Refresh();
            }

            return _groupHeaderPlaces;
        }
    }

    /// <summary>Folds the group at <paramref name="place"/> to its header, or opens it: recorded by the group's path of
    /// names, so it holds across changes of the items. What a <see cref="GroupHeader"/>'s <c>IsExpanded</c> tells.</summary>
    internal void SetGroupExpanded(int place, bool expanded)
    {
        if (place < 0 || place >= _placePaths.Count)
        {
            return;
        }

        var changed = expanded ? _collapsedGroups.Remove(_placePaths[place]) : _collapsedGroups.Add(_placePaths[place]);
        if (!changed)
        {
            return;
        }

        _groupsStale = true;
        ItemsHostPanel?.InvalidateMeasure();
    }

    /// <summary>Makes the headers of the groups, apart from the items' containers.</summary>
    public GroupHeaderGenerator GroupHeaderGenerator { get; }

    /// <summary>The style of the groups at <paramref name="level"/>: its own, or the last one for a level past them; null
    /// when there is none.</summary>
    internal GroupStyle GroupStyleOf(int level) =>
        GroupStyle.Count == 0 ? null : GroupStyle[Math.Min(level, GroupStyle.Count - 1)];

    private IReadOnlyList<GroupHeaderPlace> PlacesOfHeaders()
    {
        _placePaths.Clear();
        if (GroupStyle.Count == 0 || ItemsSource is not Core.Collections.CollectionView { IsGrouped: true } view)
        {
            return [];
        }

        var places = new List<GroupHeaderPlace>();
        var nextItem = 0;
        AddPlacesOf(view.Groups, 0, string.Empty, places, ref nextItem);

        // The items are changed through to the list on its own loop: a view changed on another thread can be ahead of
        // them for a moment. Its groups then wait for the change to arrive rather than describe items the list has not.
        if (nextItem != Items.Count)
        {
            _placePaths.Clear();
            return [];
        }

        return places;
    }

    // An inner level's groups are the items of the group above it; a folded group's inner groups take no place.
    private void AddPlacesOf(IReadOnlyList<object> groups, int level, string outerPath, List<GroupHeaderPlace> places,
        ref int nextItem)
    {
        foreach (var entry in groups)
        {
            var group = (Core.Collections.CollectionViewGroup)entry;
            // A group of no name is not the group named "": its own mark.
            var name = group.Name == null ? NoName : group.Name.ToString();
            var path = level == 0 ? name : outerPath + PathSeparator + name;
            var expanded = !_collapsedGroups.Contains(path);
            places.Add(new GroupHeaderPlace(group, level, nextItem, expanded));
            _placePaths.Add(path);
            if (group.IsBottomLevel || !expanded)
            {
                nextItem += group.ItemCount;
                continue;
            }

            AddPlacesOf(group.Items, level + 1, path, places, ref nextItem);
        }
    }

    // The headers were made through the old styles: drop them, and the items' containers with them, and make them again.
    private void OnGroupStyleChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        _groupsStale = true;
        _presenter?.RegenerateContainers();
    }

    /// <summary>The effective item list — markup-authored items, or a view over <see cref="ItemsSource"/>.</summary>
    [Content]
    public ItemCollection Items { get; }

    /// <summary>Whether <paramref name="content"/> a template part shows for this control is still this control's to
    /// show again - what a view parked for it (<c>x:KeepAlive</c>) is parked for.</summary>
    internal virtual bool HoldsContent(object content) => HasItem(content);

    /// <summary>Whether this is one of the control's items, shown or not.</summary>
    internal virtual bool HasItem(object item) => Items.Contains(item);

    bool IItemsOwner.HasItem(object item) => HasItem(item);

    bool IItemsOwner.HoldsContent(object content) => HoldsContent(content);

    void IItemsOwner.HoldShownItem(IUIComponent item) => HoldShownItem(item);

    public ItemContainerGenerator ItemContainerGenerator { get; }

    /// <summary>The index in <see cref="Items"/> of the item the keyboard is on, or -1. It is stored as the place, not as a
    /// container: a virtualizing panel hands containers to other items as it scrolls, and the focus follows whichever
    /// container shows this one. It moves with the items as they are inserted and removed.</summary>
    protected int KeyboardIndex { get; set; } = -1;

    /// <summary>The panel laying out the item containers, or null before the template is applied. Virtual for controls
    /// that split items across several panels.</summary>
    public virtual Panel ItemsHostPanel => _presenter?.Panel;

    /// <summary>Scrolls until <paramref name="item"/> is in view; a virtualizing panel makes its container on the way, as
    /// WPF's <c>ScrollIntoView</c> does. Of equal items, the first; see <see cref="ScrollIndexIntoView"/>.</summary>
    public void ScrollIntoView(object item)
    {
        if (Items.IndexOf(item) is >= 0 and var index)
        {
            ScrollIndexIntoView(index);
        }
    }

    /// <summary>Scrolls until the item at <paramref name="index"/> is in view; an index out of the items is ignored.
    /// Asked before the list is laid out - its template not built, its popup not yet shown, its items just changed - the
    /// scroll waits for the list's next layout, as WPF's does: an offset set earlier would be clamped to the old extent.
    /// It follows its item as items are added or removed before it; a later ask replaces it. A panel that cannot tell
    /// where a row it has not made stands shows only the rows it made.</summary>
    public void ScrollIndexIntoView(int index)
    {
        if (index < 0 || index >= Items.Count)
        {
            return;
        }

        _pendingScroll = index;
        ScrollIfLaidOut(arranging: false);
    }

    /// <summary>Forgets a scroll still waiting for the list's layout - a list put away before it was shown.</summary>
    internal void ForgetPendingScroll() => _pendingScroll = -1;

    // The list was laid out: a scroll asked before it could be made is made now.
    internal void OnItemsArranged() => ScrollIfLaidOut(arranging: true);

    // Only over a layout that holds - measured and arranged since the items last changed, with a viewport both ways.
    // From inside the list's arrange, a row is shown by where the panel says it stands (content coordinates); a row
    // found only by its container is shown once the arrange is over, when the row knows where it is on screen.
    private void ScrollIfLaidOut(bool arranging)
    {
        var index = _pendingScroll;
        var panel = ItemsHostPanel as MeasurableUIComponent;
        if (index < 0 || panel == null || !panel.IsMeasureValid || !panel.IsArrangeValid
            || panel.RenderSize.Width <= 0 || panel.RenderSize.Height <= 0)
        {
            return;
        }

        var viewer = panel.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault();
        if (viewer == null)
        {
            _pendingScroll = -1;
            return;
        }

        if (panel is VirtualizingPanel { IsVirtualizing: true } virtualizing)
        {
            if (virtualizing.Viewport.Width <= 0 || virtualizing.Viewport.Height <= 0)
            {
                return;
            }

            if (virtualizing.TryGetItemRect(index, out var rect))
            {
                _pendingScroll = -1;
                viewer.BringIntoView(rect);
                return;
            }
        }

        _pendingScroll = -1;
        if (arranging)
        {
            PostToLoop(() => ShowMadeRow(index));
        }
        else
        {
            ShowMadeRow(index);
        }
    }

    private void ShowMadeRow(int index)
    {
        if (ItemContainerGenerator.ContainerFromIndex(index) is UIComponent row)
        {
            row.BringIntoView();
        }
    }

    public IEnumerable ItemsSource
    {
        get => GetValue<IEnumerable>(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public DataTemplate ItemTemplate
    {
        get => GetValue<DataTemplate>(ItemTemplateProperty);
        set => SetValue(ItemTemplateProperty, value);
    }

    /// <summary>The path to the member of an item that is shown for it, as text: a list of ships shows their names by
    /// "Name". An <see cref="ItemTemplate"/> set too draws the item instead, and the path still says what letters typed at
    /// the list find it by.</summary>
    public string DisplayMemberPath
    {
        get => GetValue<string>(DisplayMemberPathProperty);
        set => SetValue(DisplayMemberPathProperty, value);
    }

    /// <summary>The card shown in the hole a drag opens at its insertion point - "what you are holding lands here".
    /// A DIFFERENT template from <see cref="ItemSkeletonTemplateProperty"/> on purpose: a loading skeleton says content
    /// is on its way, and dressing the two the same would merge two different messages. It also stays out of
    /// <see cref="IsLoadingItemsProperty"/>, so a drag never pulses the list as if it were fetching something.</summary>
    public static readonly AdamantiumProperty DropPlaceholderTemplateProperty = AdamantiumProperty.Register(
        nameof(DropPlaceholderTemplate), typeof(DataTemplate), typeof(ItemsControl), new PropertyMetadata(null));

    public DataTemplate DropPlaceholderTemplate
    {
        get => GetValue<DataTemplate>(DropPlaceholderTemplateProperty);
        set => SetValue(DropPlaceholderTemplateProperty, value);
    }

    /// <summary>Placeholder template for a not-yet-bound virtualized slot (see <see cref="ItemSkeletonTemplateProperty"/>).</summary>
    public DataTemplate ItemSkeletonTemplate
    {
        get => GetValue<DataTemplate>(ItemSkeletonTemplateProperty);
        set => SetValue(ItemSkeletonTemplateProperty, value);
    }

    /// <summary>Whether loading skeleton cards are on screen right now (see <see cref="IsLoadingItemsProperty"/>).</summary>
    public bool IsLoadingItems
    {
        get => GetValue<bool>(IsLoadingItemsProperty);
        internal set => SetReadOnlyValue(IsLoadingItemsProperty, value);
    }

    /// <summary>Picks the <see cref="DataTemplate"/> per item (when neither <see cref="ItemTemplate"/> nor
    /// <see cref="DisplayMemberPath"/> is set).</summary>
    public DataTemplateSelector ItemTemplateSelector
    {
        get => GetValue<DataTemplateSelector>(ItemTemplateSelectorProperty);
        set => SetValue(ItemTemplateSelectorProperty, value);
    }

    /// <summary>Style applied to every generated container (its real value is selection/state styling on the
    /// dedicated container types - ListBoxItem etc.; on the base it styles the ContentPresenter).</summary>
    public Style ItemContainerStyle
    {
        get => GetValue<Style>(ItemContainerStyleProperty);
        set => SetValue(ItemContainerStyleProperty, value);
    }

    public ItemsPanelTemplate ItemsPanel
    {
        get => GetValue<ItemsPanelTemplate>(ItemsPanelProperty);
        set => SetValue(ItemsPanelProperty, value);
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _presenter = GetTemplateChild("PART_ItemsPresenter") as ItemsPresenter;
        _presenter?.Connect(this);
        WatchEnd();
    }

    /// <summary>Releases the items source, whose collection may outlive this control and would otherwise keep it alive,
    /// and has each container let go of its item. Quietly: a reset would run the selection and the containers of a control
    /// nobody shows any more, and could write its emptied selection into the view model. Items that are elements of its
    /// own - not from a source - go with it, shown or not: a ribbon's tabs that were never selected among them.</summary>
    protected override void OnDiscarded()
    {
        base.OnDiscarded();
        ItemContainerGenerator.Clear();
        DiscardOwnItems();
        LetGoOfHeldItems();
        Items?.LetGoOfSource();
    }

    private void LetGoOfHeldItems()
    {
        foreach (var (held, holder) in _heldItems)
        {
            if (!IsShownElsewhere(held)) LetGo(held, holder);
        }

        _heldItems.Clear();
    }

    private bool IsShownElsewhere(IUIComponent item)
    {
        if (item.VisualParent == null) return false;

        for (var node = item.VisualParent; node != null; node = node.VisualParent ?? node.LogicalParent as IUIComponent)
        {
            if (ReferenceEquals(node, this)) return false;
        }

        return true;
    }

    private void DiscardOwnItems()
    {
        if (ItemsSource != null || Items == null)
        {
            return;
        }

        foreach (var item in Items)
        {
            if (item is UIComponent { RootVisual: null, IsDiscarded: false, IsAwaitingReturn: false } element)
            {
                DiscardedVisuals.PublishSubtree(element);
            }
        }
    }

    /// <summary>Drops the presenter with its template; it holds the panel, every container and the recycle pool, which a
    /// theme swap would otherwise leak. The generator lets go of the containers it made too: they go with the template,
    /// and the next presenter makes its own - handed one of these, it showed a row the old template had taken down with it
    /// (a list under a collapsed panel through a theme swap).</summary>
    public override void OnRemoveTemplate()
    {
        StopWatchingEnd();
        base.OnRemoveTemplate();
        _presenter = null;
        ItemContainerGenerator.Clear();
    }

    /// <summary>Takes the containers out of the presenter's panel before the template goes: an item that is its own
    /// container is shown again by the next template, and taking the template down would otherwise reach into it; a
    /// virtualizing panel left serving this control would take the containers out of the next template's panel.</summary>
    protected override void OnTemplateRemoving()
    {
        base.OnTemplateRemoving();
        _presenter?.Disconnect();
    }

    /// <summary>Connect an items host that arrives AFTER OnApplyTemplate - e.g. a MenuItem whose PART_ItemsPresenter lives in
    /// its submenu Popup's lazily-built <see cref="Popup.ChildTemplate"/>, so GetTemplateChild couldn't find it up front.</summary>
    protected void ConnectPresenter(ItemsPresenter presenter)
    {
        if (!ReferenceEquals(_presenter, presenter))
        {
            _presenter?.Disconnect();
        }

        _presenter = presenter;
        _presenter?.Connect(this);
    }

    private static void OnItemsSourceChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var list = (ItemsControl)a;
        // Groups folded in one source are not folded in another that has groups of the same names.
        list._collapsedGroups.Clear();
        list._groupsStale = true;
        list.ApplyItemsSource(e.NewValue as IEnumerable);
    }

    /// <summary>Applies a new ItemsSource to the effective item list. Base points <see cref="Items"/> straight at the
    /// source; overridden where the source is projected into a different backing list (TreeView flattens a tree into its
    /// rows and points Items at THOSE).</summary>
    protected virtual void ApplyItemsSource(IEnumerable newValue) => Items.SetSource(newValue);

    private static void OnItemTemplateChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        ((ItemsControl)a).OnItemTemplateChangedCore();
        OnRegenerateContainers(a, e);
    }

    private static object CoerceItemTemplate(AdamantiumComponent a, object baseValue) =>
        baseValue is DataTemplate ? baseValue : ((ItemsControl)a)._memberTemplate ?? baseValue;

    private static void OnDisplayMemberPathChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var list = (ItemsControl)a;
        var path = e.NewValue as string;
        var isNamed = !string.IsNullOrEmpty(path);
        list._readMember = isNamed ? TreeChildResolver.ForValuePath(path) : null;
        list._memberTemplate = isNamed ? MemberTemplate(path) : null;
        list.CoerceValue(ItemTemplateProperty);
    }

    private static DataTemplate MemberTemplate(string path) => new(() =>
    {
        var text = new TextBlock();
        var result = new TemplateResult { RootComponent = text };
        result.AddBinding(text, nameof(TextBlock.Text), new Binding(path));
        return result;
    });

    /// <summary>Reads the member of the item that <see cref="DisplayMemberPath"/> names; false for no path.</summary>
    internal bool TryGetShownMember(object item, out object member)
    {
        member = _readMember?.Invoke(item);
        return _readMember != null;
    }

    /// <summary>What the first text the item template shows of an item says; empty without one.</summary>
    internal string ReadTemplateText(object item)
    {
        using var row = new TemplateTextReader(this);
        return row.Read(item);
    }

    /// <summary>What letters typed at the list find an item by: the member it shows, what its row says - an enum's value
    /// by its name in the user's language - or its own text; empty for one that a template draws without a text.</summary>
    internal string SearchTextOf(object item, TemplateTextReader rows)
    {
        if (TryGetShownMember(item, out var member))
        {
            return Convert.ToString(member, Languages.Culture) ?? string.Empty;
        }

        return rows.Read(item) is { Length: > 0 } shown ? shown : OwnTextOf(item);
    }

    private string OwnTextOf(object item) => item switch
    {
        string text => text,
        ContentControl { Content: not IUIComponent } container => OwnTextOf(container.Content),
        null or IUIComponent => string.Empty,
        _ when ItemTemplate != null || ItemTemplateSelector != null => string.Empty,
        Enum value => EnumNames.Of(value),
        _ => Convert.ToString(item, Languages.Culture) ?? string.Empty
    };

    /// <summary>Called when ItemTemplate or ItemTemplateSelector changes, before containers regenerate. Overridden where
    /// the template drives the backing list (TreeView resolves each node's children from the HierarchicalDataTemplate's
    /// ItemsSource path).</summary>
    protected virtual void OnItemTemplateChangedCore() { }

    // ItemTemplate / ItemTemplateSelector / ItemContainerStyle changed: existing containers were projected through the
    // old settings, so drop them and re-generate.
    private static void OnRegenerateContainers(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        ((ItemsControl)a)._presenter?.RegenerateContainers();
    }

    private static void OnItemsPanelChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        // Rebuilding throws the live items panel away and builds an identical replacement - the containers follow the
        // new one while the visual tree carries on arranging the old. So only do it when the template ACTUALLY changed:
        // re-applying a style re-assigns this property, and the same template arriving twice must not cost a panel.
        if (ReferenceEquals(e.OldValue, e.NewValue)) return;

        ((ItemsControl)a)._presenter?.Rebuild();
    }

    private void OnItemsCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (ItemsSource == null)
        {
            NoteAuthored(e);
        }

        MoveKeyboardWith(e);
        if (_pendingScroll >= 0) _pendingScroll = Followed(_pendingScroll, e);   // still the item asked for
        _groupsStale = true;
        _presenter?.OnItemsChanged(e);
        LetGoOfRemovedItems(e);
        LetGoOfParkedItems(e);
        OnItemsChanged(e);
    }

    // An item that is its own container leaving the list goes as its author left it, not hidden by the panel.
    private void LetGoOfParkedItems(NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Move)
        {
            return;
        }

        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            ItemContainerGenerator.LetGoOfParkedNotAmong(Items);
            return;
        }

        foreach (var old in e.OldItems?.OfType<IUIComponent>() ?? [])
        {
            if (e.NewItems?.Contains(old) != true)
            {
                ItemContainerGenerator.LetGoOfParked(old);
            }
        }
    }

    private void LetGoOfRemovedItems(NotifyCollectionChangedEventArgs e)
    {
        if (_heldItems.Count == 0 || e.Action == NotifyCollectionChangedAction.Move) return;

        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            var still = new HashSet<IUIComponent>(Items.OfType<IUIComponent>());
            List<IUIComponent> gone = null;
            foreach (var held in _heldItems.Keys)
            {
                if (!still.Contains(held)) (gone ??= []).Add(held);
            }

            foreach (var held in gone ?? [])
            {
                LetGoOfItem(held);
            }

            return;
        }

        foreach (var old in e.OldItems?.OfType<IUIComponent>() ?? [])
        {
            if (e.NewItems?.Contains(old) != true) LetGoOfItem(old);
        }
    }

    /// <summary>What holds the elements among this list's items: the list itself, or - for a list in a control's template
    /// handed its items by a template binding - that control, as a part of a template does not take what a page gave.
    /// </summary>
    internal FundamentalUIComponent Holder =>
        IsGivenByTemplate(ItemsSourceProperty) && TemplatedParent is FundamentalUIComponent outer
            ? (outer as ItemsControl)?.Holder ?? outer
            : this;

    /// <summary>What holds the containers this list's generator makes: the list, but for one whose containers another
    /// control makes for it (a tab strip's tabs, made by its TabControl).</summary>
    internal virtual FundamentalUIComponent ContainerHolder => this;

    /// <summary>Takes an element among the items as a logical child once its panel first shows it, and holds it from then
    /// on, shown or not, until it leaves the items. Not before: a menu never opened does not take - and style - its rows.
    /// Taken from the items source, the element is held only if nothing holds it.</summary>
    internal void HoldShownItem(IUIComponent item)
    {
        if (item == null || !IsOwnItem(item)) return;

        var holder = Holder;
        if (item.LogicalParent == null)
        {
            holder.AddLogicalChild(item);
        }
        else if (!ReferenceEquals(item.LogicalParent, holder))
        {
            return;
        }

        _heldItems[item] = holder;
    }

    private bool IsOwnItem(IUIComponent item) =>
        AuthoredIn.TryGetValue(item, out var owner) && ReferenceEquals(owner, this) || _taken.TryGetValue(item, out _);

    private void LetGoOfItem(IUIComponent item)
    {
        if (_heldItems.Remove(item, out var holder)) LetGo(item, holder);
    }

    private static void LetGo(IUIComponent held, FundamentalUIComponent holder)
    {
        if (ReferenceEquals(held.LogicalParent, holder)) holder.RemoveLogicalChild(held);
    }

    /// <summary>Takes a container the generator made as a logical child: the list holds its containers, from when they are
    /// shown - pooled ones too - until the generator lets them go; its panel only shows them.</summary>
    internal void HoldContainer(IUIComponent container)
    {
        _containersHeldBy ??= ContainerHolder;
        if (container != null && !ReferenceEquals(container.LogicalParent, _containersHeldBy))
        {
            _containersHeldBy.AddLogicalChild(container);
        }
    }

    internal void LetGoOfContainer(IUIComponent container)
    {
        if (container != null && _containersHeldBy != null) LetGo(container, _containersHeldBy);
    }

    /// <summary>The generator let go of every container: the next ones are held by whatever holds them then.</summary>
    internal void ContainersLetGo() => _containersHeldBy = null;

    // An element written into Items belongs to this control, shown or not yet - a tab never opened still owns its buttons.
    private void NoteAuthored(NotifyCollectionChangedEventArgs e)
    {
        foreach (var old in e.OldItems?.OfType<IUIComponent>() ?? [])
        {
            if (AuthoredIn.TryGetValue(old, out var owner) && owner == this)
            {
                AuthoredIn.Remove(old);
            }
        }

        foreach (var item in e.NewItems?.OfType<IUIComponent>() ?? [])
        {
            AuthoredIn.AddOrUpdate(item, this);
        }
    }

    /// <summary>Whether <paramref name="item"/> may be shown here, remembering an element taken from the items source.
    /// An element that stands somewhere else - written into another items control, or already in the tree - is not:
    /// showing it would pull it out of where it stands. Its slot stays empty and the mistake is logged once.</summary>
    internal bool TryTake(object item)
    {
        if (item is not IUIComponent element)
        {
            return true;
        }

        var elsewhere = AuthoredIn.TryGetValue(element, out var owner) && (ShowsFor(owner) || owner.Items.Contains(element))
            ? !ShowsFor(owner)
            : !_taken.TryGetValue(element, out _) && (element.VisualParent != null || element.LogicalParent != null);
        if (!elsewhere)
        {
            _taken.AddOrUpdate(element, null);
            return true;
        }

        if (!Refused.TryGetValue(element, out _))
        {
            Refused.AddOrUpdate(element, null);
            Serilog.Log.Logger.Error(
                "{Control} was given {Element} to show, which already stands elsewhere in the tree; it is left where it is. An element has one place: give the list data and draw it with a template",
                GetType().Name, element.GetType().Name);
        }

        return false;
    }

    internal static ItemsControl AuthoredOwner(IUIComponent element)
    {
        return element != null && AuthoredIn.TryGetValue(element, out var owner) ? owner : null;
    }

    // The control an element was written into shows it - itself, or a list of its own template it hands its items to.
    private bool ShowsFor(ItemsControl owner)
    {
        for (IAdamantiumComponent node = this; node != null; node = (node as IFundamentalUIComponent)?.TemplatedParent)
        {
            if (node == owner)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The items collection changed. For a subclass that keeps something derived from it - a selection named
    /// before the items existed, say.</summary>
    protected virtual void OnItemsChanged(NotifyCollectionChangedEventArgs e) { }

    // --- Container seam (override in selectable controls, e.g. ListBox -> ListBoxItem) -----------------------------

    /// <summary>True if the item is already a ready-to-host UI element (used as its own container, no wrapping).</summary>
    protected internal virtual bool IsItemItsOwnContainer(object item) => item is IUIComponent;

    /// <summary>Creates the container for <paramref name="item"/>. Base = a <see cref="ContentPresenter"/> carrying the
    /// ItemContainerStyle (the item lets a subclass pick a different container - e.g. a Separator for an ISeparatorItem).</summary>
    protected internal virtual IUIComponent GetContainerForItem(object item)
    {
        var presenter = new ContentPresenter();
        // Into the Styles collection (a user style applied AFTER the theme), not AttachStyles which runs before the
        // container is themed and would be overwritten by it - see ListBox.GetContainerForItem.
        if (ItemContainerStyle != null) presenter.Styles.Add(ItemContainerStyle);
        return presenter;
    }

    /// <summary>Whether a recycled <paramref name="container"/> can show <paramref name="item"/>. A control whose containers
    /// differ by item says no to one that does not fit, and a new container is made for the item.</summary>
    protected internal virtual bool CanReuseContainer(IUIComponent container, object item) => true;

    /// <summary>Binds a (new or recycled) container to <paramref name="item"/>: DataContext + content + item template.
    /// <para>A container that IS its own item has nothing to bind - it carries what its author wrote - and binding it
    /// would make it its own content. Subclasses hooking their containers still get the call, and should guard only the
    /// binding half the same way.</para></summary>
    protected internal virtual void PrepareContainer(IUIComponent container, object item)
    {
        if (ReferenceEquals(container, item)) return;

        // A HierarchicalDataTemplate + a headered container (MenuItem / TreeViewItem) = one tree level: draw the item as
        // the header via the HDT, bind this container's OWN items to the node's children, and re-apply the SAME template to
        // them so the tree unrolls recursively. Set the child template + style BEFORE ItemsSource (setting the source is
        // what triggers child-container generation). See HierarchicalDataTemplate.
        if (ItemTemplate is HierarchicalDataTemplate hdt && container is IHeaderedItemsControl headered && container is ItemsControl childItems)
        {
            childItems.DataContext = item;
            headered.Header = item;
            headered.HeaderTemplate = hdt;
            childItems.ItemContainerStyle = hdt.ItemContainerStyle ?? ItemContainerStyle;
            childItems.ItemTemplate = hdt.ItemTemplate ?? hdt;
            if (hdt.ItemsSource != null) childItems.SetBinding(ItemsSourceProperty, (BindingBase)hdt.ItemsSource.Clone());
            return;
        }

        if (container is IHeaderedItemsControl row && container is ItemsControl rowItems)
        {
            rowItems.DataContext = item;
            row.Header = item;
            row.HeaderTemplate = ItemTemplate ?? ItemTemplateSelector?.SelectTemplate(item, (AdamantiumComponent)container);
            return;
        }

        if (container is ContentPresenter presenter)
        {
            presenter.DataContext = item;
            presenter.ContentTemplate = ItemTemplate;
            presenter.ContentTemplateSelector = ItemTemplateSelector;
            presenter.Content = item;
        }
    }

    /// <summary>A container that takes the focus puts the keyboard on its item.</summary>
    protected override void OnGotFocus(RoutedEventArgs e)
    {
        base.OnGotFocus(e);

        if (e.OriginalSource == this)
        {
            _ringWasVisible = UIContext?.Focus.IsFocusVisible == true;
            return;
        }

        for (var node = e.OriginalSource as IUIComponent; node != null && node != this; node = node.VisualParent)
        {
            var index = ItemContainerGenerator.IndexFromContainer(node);
            if (index >= 0)
            {
                KeyboardIndex = index;
                return;
            }
        }
    }

    /// <summary>Tab enters at the row the keyboard is on. A row scrolled out of the window is scrolled back, and the list
    /// holds the focus until its container arrives.</summary>
    IInputComponent IKeyboardEntry.KeyboardEntry()
    {
        if (KeyboardIndex < 0 || KeyboardIndex >= Items.Count)
        {
            return null;
        }

        if (ItemContainerGenerator.ContainerFromIndex(KeyboardIndex) is { } container)
        {
            return container is IInputComponent row && FocusManager.CanFocus(row) && KeyboardNavigation.GetIsTabStop(row)
                ? row
                : null;
        }

        if (!FocusManager.CanFocus(this))
        {
            return null;
        }

        ScrollIndexIntoView(KeyboardIndex);
        return this;
    }

    /// <summary>A container made or rebound for an item now stands at <paramref name="index"/>: a virtualizing list makes
    /// rows as it scrolls, so state stored by index (a highlight) reaches the row here.</summary>
    internal virtual void OnContainerPlaced(IUIComponent container, int index)
    {
    }

    internal void FollowKeyboard(IUIComponent container, int index)
    {
        if (index != KeyboardIndex)
        {
            LetGoOfFocus(container);
            return;
        }

        var focused = UIContext?.Focus.Focused;
        var ownsFocus = ReferenceEquals(focused, this) || ItemContainerGenerator.IndexFromContainer(focused as IUIComponent) >= 0;
        if (ownsFocus && container is IInputComponent { Focusable: true, IsFocused: false } input)
        {
            FocusManager.Return(input, ReferenceEquals(focused, this) ? _ringWasVisible : UIContext?.Focus.IsFocusVisible == true);
        }
    }

    internal void LetGoOfFocus(IUIComponent container)
    {
        if (container is IInputComponent { IsFocused: true } && Focusable)
        {
            var ring = UIContext?.Focus.IsFocusVisible == true;
            FocusManager.Focus(this, NavigationMethod.Unspecified);
            _ringWasVisible = ring;
        }
    }

    private void MoveKeyboardWith(NotifyCollectionChangedEventArgs e)
    {
        if (KeyboardIndex >= 0 && Followed(KeyboardIndex, e) is var followed && followed != KeyboardIndex)
        {
            KeyboardIndex = followed;
        }
    }

    // Where an item's index stands after the items change: moved with the items before it, -1 once its item is gone or
    // the list is reset.
    private static int Followed(int index, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                if (e.NewStartingIndex < 0) return -1;
                return e.NewStartingIndex <= index ? index + e.NewItems.Count : index;

            case NotifyCollectionChangedAction.Remove:
                if (e.OldStartingIndex < 0 || index < e.OldStartingIndex + e.OldItems.Count && index >= e.OldStartingIndex)
                {
                    return -1;
                }

                return e.OldStartingIndex < index ? index - e.OldItems.Count : index;

            case NotifyCollectionChangedAction.Move:
                if (index >= e.OldStartingIndex && index < e.OldStartingIndex + e.OldItems.Count)
                {
                    return e.NewStartingIndex + (index - e.OldStartingIndex);
                }

                if (e.OldStartingIndex < index) index -= e.OldItems.Count;
                if (e.NewStartingIndex <= index) index += e.OldItems.Count;
                return index;

            case NotifyCollectionChangedAction.Reset:
                return -1;

            default:
                return index;
        }
    }

    /// <summary>Releases a container's item so it can be recycled. Crucially does NOT clear Content - that would tear
    /// down the item template's visual (and its GPU buffers); the container keeps its visual and is rebound to a new
    /// item (its DataContext) on reuse, so the buffers are reused, not recreated every scroll frame.</summary>
    protected internal virtual void ClearContainer(IUIComponent container)
    {
        if (container is ContentPresenter presenter)
            presenter.DataContext = null;
        else if (container is IHeaderedItemsControl and ItemsControl headered)
            headered.DataContext = null;
    }

    // IContainer: markup children flow into Items.
    void IContainer.AddOrSetChildComponent(object component) => Items.Add(component);

    void IContainer.RemoveAllChildComponents() => Items.Clear();

    IReadOnlyList<object> IContainer.GetChildComponents() => Items.ToList();

    void IContainer.InsertChildComponent(int index, object component) => Items.Insert(index, component);

    void IContainer.RemoveChildComponentAt(int index) => Items.RemoveAt(index);

    protected override AutomationPeer OnCreateAutomationPeer() =>
        TemplatedParent == null ? new GroupAutomationPeer(this) : null;
}
