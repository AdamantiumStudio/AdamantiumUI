using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>A <see cref="Selector"/> hosting items in <see cref="ListBoxItem"/>s, with multi-selection via
/// <see cref="SelectionMode"/>. <see cref="SelectedItems"/> is settable and two-way: a view-model's own collection stays in
/// sync.</summary>
public class ListBox : Selector
{
    static ListBox()
    {
        // A list box takes keyboard focus (arrow-key navigation delegates to its items) - opt in, base default is false.
        FocusableProperty.OverrideMetadata(typeof(ListBox), new PropertyMetadata(true));

        // For Tab the list is a DOORWAY, not a stop: it is entered once - landing on an item - and the next Tab leaves
        // the whole list. Without the first half Tab stopped ON the list and never got inside it; without the second it
        // would walk every row before reaching whatever is underneath.
        KeyboardNavigation.IsTabStopProperty.OverrideMetadata(typeof(ListBox), new PropertyMetadata(false));
        KeyboardNavigation.TabNavigationProperty.OverrideMetadata(typeof(ListBox),
            new PropertyMetadata(KeyboardNavigationMode.Once));

        // The arrows are the LIST's own business, not the navigator's: they move the SELECTION, and the focus and the
        // scroll follow it. The navigator only ever gets keys nobody claimed, so claiming them here is what stops the
        // focus wandering off to a neighboring control instead of down the rows.
    }

    public static readonly AdamantiumProperty FollowsScrollProperty = AdamantiumProperty.Register(nameof(FollowsScroll),
        typeof(bool), typeof(ListBox), new PropertyMetadata(false, (a, _) => ((ListBox)a).WatchEnd()));

    // The list's own scroll viewer while it follows its end; whether it follows now - the reader's own scrolling says,
    // standing at the end or not - and the sizes last seen, a change of which is the content's, not the reader's.
    private ScrollViewer _followed;
    private bool _following = true;
    private Mathematics.Vector2<double> _seenOffset;
    private Size<double> _seenExtent;
    private Size<double> _seenViewport;
    private bool _endPosted;

    /// <summary>Whether a vertical list keeps its end in view as it grows - an output, a log - while it stands at its end.
    /// Scrolled up, it stays where it was until it is brought to the end again. Off by default.</summary>
    public bool FollowsScroll
    {
        get => GetValue<bool>(FollowsScrollProperty);
        set => SetValue(FollowsScrollProperty, value);
    }

    /// <summary>Runs on a double click on a row, or Enter on the row selected, with the item as the parameter.</summary>
    public static readonly AdamantiumProperty ItemActivatedCommandProperty = AdamantiumProperty.Register(
        nameof(ItemActivatedCommand), typeof(ICommand), typeof(ListBox), new PropertyMetadata(null));

    public ICommand ItemActivatedCommand
    {
        get => GetValue<ICommand>(ItemActivatedCommandProperty);
        set => SetValue(ItemActivatedCommandProperty, value);
    }

    /// <summary>Raised on the same gesture, for whoever would rather have an event than a command.</summary>
    public event EventHandler<ItemActivatedEventArgs> ItemActivated;

    public ListBox() => AddHandler(PointerEvents.PointerPressedEvent, new PointerPressedEventHandler(OnPressed), handledEventsToo: true);

    private void OnPressed(object sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount != 2 || e.ChangedButton != MouseButtons.Left || !IsNearestList(e.OriginalSource as IUIComponent))
        {
            return;
        }

        // WHAT WAS DOUBLE CLICKED is what is selected: the first of the two presses selected it, which is the same rule
        // a single click follows.
        if (SelectedItem is not { } item) return;

        Activate(item);
        e.Handled = true;
    }

    private void Activate(object item)
    {
        ItemActivated?.Invoke(this, new ItemActivatedEventArgs(item));

        if (ItemActivatedCommand is { } command && command.CanExecute(item)) command.Execute(item);
    }

    // A list inside a row of this one answers a double click on its own rows; this one does not answer it too.
    private bool IsNearestList(IUIComponent pressed)
    {
        for (var at = pressed; at != null; at = at.VisualParent)
        {
            if (at is ListBox list)
            {
                return ReferenceEquals(list, this);
            }
        }

        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Enter && SelectedItem is { } item
            && (ItemActivatedCommand != null || ItemActivated != null))
        {
            Activate(item);
            e.Handled = true;
            return;
        }

        OnNavigationKey(e);
    }

    private void OnNavigationKey(KeyEventArgs e)
    {
        if (e.Handled || Items == null || Items.Count == 0) return;

        var direction = DirectionOf(e.Key);
        if (direction == null || ItemsHostPanel is not INavigablePanel host) return;

        // The list KEEPS its arrows whether or not they lead anywhere: running out of rows must not hand the focus to
        // whatever sits beside the list, and one arrow too many should not cost you your place in it.
        e.Handled = true;

        // Nothing selected yet: the first press takes the first item, whichever key it was.
        if (SelectedIndex < 0)
        {
            SelectOnly(0);
            if (SelectedIndex >= 0) ShowSelected(SelectedIndex);
            return;
        }

        // WHICH item is next is the PANEL's answer, not ours: it is the one that knows whether the items stand in a
        // column, a row, or a grid of wrapped lines. Stepping the index by one instead - as this did - reads as "down"
        // meaning "the next chip along" in a wrapped list, which is not what the arrow pointed at.
        var index = NextIndex(host, direction.Value);
        if (index < 0 || index >= Items.Count) return;

        SelectOnly(index);
        if (SelectedIndex >= 0) ShowSelected(SelectedIndex);
    }

    /// <summary>The item an arrow leads to. Normally the panel's answer, from the geometry of the row the selection is
    /// on - but a selection that has been SCROLLED AWAY FROM has no container to ask about, and answering "nowhere"
    /// there left the keyboard dead until something visible was selected again. Item order is the only thing that still
    /// means anything in that state, so the arrow steps through it and the view comes back to the selection.</summary>
    private int NextIndex(INavigablePanel host, FocusNavigationDirection direction)
    {
        var current = ItemContainerGenerator.ContainerFromIndex(SelectedIndex);
        if (current is { Visibility: Visibility.Visible } && host.Navigate(current, direction) is { } next)
        {
            return ItemContainerGenerator.IndexFromContainer(next);
        }

        return current is { Visibility: Visibility.Visible }
            ? -1                                                        // on screen, and the panel says there is nothing that way
            : SelectedIndex + (direction is FocusNavigationDirection.Down or FocusNavigationDirection.Right ? 1 : -1);
    }

    private static FocusNavigationDirection? DirectionOf(Key key) => key switch
    {
        Key.LeftArrow => FocusNavigationDirection.Left,
        Key.RightArrow => FocusNavigationDirection.Right,
        Key.UpArrow => FocusNavigationDirection.Up,
        Key.DownArrow => FocusNavigationDirection.Down,
        _ => null
    };

    /// <summary>Put the focus on the newly selected row and scroll it into view.</summary>
    private void ShowSelected(int index)
    {
        KeyboardIndex = index;
        var container = ItemContainerGenerator.ContainerFromIndex(index);
        if (container is IInputComponent focusable && container.Visibility == Visibility.Visible)
        {
            FocusManager.Focus(focusable, NavigationMethod.Directional);
        }

        // Ask the panel by index: a container's position lags one layout behind, which makes held arrow keys overshoot.
        // The container path is for panels that cannot place an item by index.
        if (ItemsHostPanel is VirtualizingPanel panel && panel.TryGetItemRect(index, out var rect))
        {
            EnclosingScrollViewer()?.BringIntoView(rect);
            return;
        }

        (container as UIComponent)?.BringIntoView();
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        WatchEnd();
    }

    public override void OnRemoveTemplate()
    {
        StopWatchingEnd();
        base.OnRemoveTemplate();
    }

    // The list's own scroll viewer watched while it follows its end - none of the page around it.
    private void WatchEnd()
    {
        var viewer = FollowsScroll ? GetTemplateChild("PART_ScrollHost") as ScrollViewer : null;
        if (ReferenceEquals(viewer, _followed))
        {
            return;
        }

        StopWatchingEnd();
        _followed = viewer;
        // Turned on - or the template made anew - it follows only standing at the end: the reader up the list stays.
        _following = viewer == null || StandsAtEnd(viewer.ScrollOffset.Y, viewer.ExtentSize, viewer.ViewportSize);
        if (viewer != null)
        {
            _seenOffset = viewer.ScrollOffset;
            _seenExtent = viewer.ExtentSize;
            _seenViewport = viewer.ViewportSize;
            viewer.ScrollChanged += OnFollowedScrollChanged;
        }
    }

    private void StopWatchingEnd()
    {
        if (_followed != null)
        {
            _followed.ScrollChanged -= OnFollowedScrollChanged;
            _followed = null;
        }
    }

    // The offset moved: the reader scrolled - or the list went to its end - and it follows from now on if it stands at the
    // end; the scroll viewer tells no move of less than a pixel of its bar, so the end may be the one before the sizes
    // changed. The content's or the window's size changed while it follows: to the end again - once the change is
    // through, not inside it, and not while the reader pulls the list past its end.
    private void OnFollowedScrollChanged(object sender, EventArgs e)
    {
        var viewer = (ScrollViewer)sender;
        var offset = viewer.ScrollOffset.Y;
        var scrolled = !viewer.ScrollOffset.Equals(_seenOffset);
        var resized = !viewer.ExtentSize.Equals(_seenExtent) || !viewer.ViewportSize.Equals(_seenViewport);
        var atEnd = StandsAtEnd(offset, viewer.ExtentSize, viewer.ViewportSize);
        if (scrolled)
        {
            _following = atEnd || (resized && StandsAtEnd(offset, _seenExtent, _seenViewport));
        }
        else if (!resized)
        {
            _following = atEnd;
        }

        _seenOffset = viewer.ScrollOffset;
        _seenExtent = viewer.ExtentSize;
        _seenViewport = viewer.ViewportSize;
        if (!resized || !_following || atEnd || _endPosted)
        {
            return;
        }

        _endPosted = true;
        LoopSignal.Post(() =>
        {
            _endPosted = false;
            if (_followed is { } followed && _following && followed.OverscrollOffset.Equals(default(Mathematics.Vector2<double>)))
            {
                followed.SetScrollOffset(new Mathematics.Vector2<double>(followed.ScrollOffset.X,
                    EndOf(followed.ExtentSize, followed.ViewportSize)));
                // The list's own move, told or not: not the reader's.
                _seenOffset = followed.ScrollOffset;
            }
        });
    }

    // Within half a pixel of it: the end, however the offset rounds.
    private static bool StandsAtEnd(double offset, Size<double> extent, Size<double> viewport) =>
        offset >= EndOf(extent, viewport) - 0.5;

    private static double EndOf(Size<double> extent, Size<double> viewport) => Math.Max(0, extent.Height - viewport.Height);

    private ScrollViewer EnclosingScrollViewer()
    {
        for (IUIComponent node = ItemsHostPanel; node != null; node = node.VisualParent)
        {
            if (node is ScrollViewer viewer) return viewer;
        }

        return null;
    }

    private HashSet<object> _selectedSet = [];  // O(1) membership truth - used to reflect selection onto (recycled) containers
    private int _anchorIndex = -1;              // Extended-mode Shift-range anchor

    public static readonly AdamantiumProperty SelectionModeProperty = AdamantiumProperty.Register(nameof(SelectionMode),
        typeof(SelectionMode), typeof(ListBox), new PropertyMetadata(SelectionMode.Single));

    public static readonly AdamantiumProperty SelectedItemsProperty = AdamantiumProperty.Register(nameof(SelectedItems),
        typeof(IList), typeof(ListBox),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedItemsChanged));

    /// <summary>How clicks change the selection. Default <see cref="SelectionMode.Single"/>.</summary>
    public SelectionMode SelectionMode
    {
        get => GetValue<SelectionMode>(SelectionModeProperty);
        set => SetValue(SelectionModeProperty, value);
    }

    /// <summary>
    /// The full set of selected items. Settable and two-way bindable: bind a view-model <see cref="ObservableCollection{T}"/>
    /// and the control keeps it in sync both ways (it mutates this instance as the user selects, and reflects external
    /// mutations onto the selection). Use an <see cref="INotifyCollectionChanged"/> collection for the view-model->control
    /// direction.
    /// </summary>
    public IList SelectedItems
    {
        get => GetValue<IList>(SelectedItemsProperty);
        set => SetValue(SelectedItemsProperty, value);
    }

    // --- Property callbacks ---------------------------------------------------------------------------------------

    // Selector raises these when SelectedIndex/SelectedItem is set from OUTSIDE (binding/code). ListBox routes them through
    // its multi-select machinery so the bound SelectedItems collection and the set stay consistent with the primary.
    protected override void OnSelectedIndexSet(int index)
    {
        if (index >= 0 && index < Items.Count) SelectOnly(index); else ClearSelection();
    }

    protected override void OnSelectedItemSet(object item)
    {
        var index = IndexOfItem(item);
        if (item != null && index < 0)
        {
            AwaitSelection(item);
            ShowAwaited();
            return;
        }

        if (index >= 0) SelectOnly(index); else ClearSelection();
    }

    protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e)
    {
        base.OnItemsChanged(e);

        var pending = TakePendingSelectionIndex();
        if (pending >= 0)
        {
            SelectOnly(pending);
            return;
        }

        if (AwaitsSelection || _selectedSet.Count == 0)
        {
            return;
        }

        var kept = (SelectedItems?.Cast<object>() ?? _selectedSet).Where(item => IndexOfItem(item) >= 0).ToList();
        var primary = IndexOfItem(SelectedItem);
        if (primary < 0 && kept.Count > 0) primary = IndexOfItem(kept[^1]);
        if (kept.Count == _selectedSet.Count && primary == SelectedIndex) return;

        ApplySelection(kept, primary, writeBoundList: true);
    }

    private static void OnSelectedItemsChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var listBox = (ListBox)a;
        listBox.Follow(SelectedItemsProperty, e.NewValue as INotifyCollectionChanged, listBox.OnSelectedItemsCollectionChanged);
        if (listBox.SyncingSelection) return;   // our own create-on-demand, not an external (re)bind - don't re-read it
        listBox.AdoptBoundSelection();
    }

    // The view-model mutated the bound collection (the control->view-model direction is guarded out via SyncingSelection).
    private void OnSelectedItemsCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (SyncingSelection) return;
        AdoptBoundSelection();
    }

    // --- Selection core -------------------------------------------------------------------------------------------

    // Apply a new selection (the full set of items) + the primary index, then propagate everywhere: the single-selection
    // properties, the bound SelectedItems collection (unless it IS the source of this change), the containers, the event.
    private void ApplySelection(IReadOnlyList<object> items, int primaryIndex, bool writeBoundList)
    {
        // Only materialize the internal mirror collection when there is actually something to store. Creating an empty one
        // eagerly (the ctor seeds SelectedIndex=-1 -> ClearSelection, and base-property seeding now runs that before the
        // SelectedItems slot exists) would pin SelectedItems at Local priority and mask a later two-way {Binding}
        // (Binding < Local), silently isolating the view-model's collection.
        if (writeBoundList && items.Count > 0) EnsureSelectedItems();
        ForgetAwaitedSelection();
        var chosen = primaryIndex >= 0 && primaryIndex < Items.Count ? Items[primaryIndex] : null;
        var primary = chosen;
        SetSelectedProperties(ref primaryIndex, ref primary);

        // The source answered with another, or none: that is the selection - the one there was, when it kept its own -
        // and the bound list is told of it too, but not while it is telling of a change itself.
        if (!Equals(primary, chosen))
        {
            items = primary == null ? [] : _selectedSet.Contains(primary) ? _selectedSet.ToList() : [primary];
            _anchorIndex = primaryIndex;
            if (!writeBoundList) Core.LoopSignal.Post(WriteBoundList);
        }

        var newSet = new HashSet<object>(items);
        var changed = !newSet.SetEquals(_selectedSet);
        _selectedSet = newSet;
        if (writeBoundList) WriteBoundList(items);

        UpdateContainersSelection();
        if (changed) RaiseSelectionChanged();
    }

    private void WriteBoundList() => WriteBoundList(_selectedSet.ToList());

    private void WriteBoundList(IReadOnlyList<object> items)
    {
        var nested = SyncingSelection;
        SyncingSelection = true;
        SyncBoundList(items);
        SyncingSelection = nested;
    }

    // Reconcile the bound SelectedItems collection to exactly 'items' (minimal diff so observers see granular changes, not
    // a Reset). Runs under SyncingSelection so the CollectionChanged handler ignores these (our own) edits.
    private void SyncBoundList(IReadOnlyList<object> items)
    {
        var list = SelectedItems;
        if (list == null) return;
        var desired = new HashSet<object>(items);
        for (var i = list.Count - 1; i >= 0; i--)
            if (!desired.Contains(list[i])) list.RemoveAt(i);
        foreach (var item in items)
            if (!list.Contains(item)) list.Add(item);
    }

    // The bound collection became the source (replaced via binding, or the view-model mutated it): rebuild the selection
    // from its contents (the primary is the last entry) WITHOUT writing back to it.
    private void AdoptBoundSelection()
    {
        var items = SelectedItems?.Cast<object>().ToList() ?? [];
        var primary = items.Count > 0 ? IndexOfItem(items[^1]) : -1;
        ApplySelection(items, primary, writeBoundList: false);
    }

    // Create the mirror collection on demand (when nothing was bound) so SelectedItems is usable without a binding. We
    // can't seed it in the ctor: a local value there outranks a {Binding} (Local > Binding in ValuePriority), which would
    // silently block two-way binding to a view-model collection. Guarded so the property callback skips AdoptBoundSelection.
    private void EnsureSelectedItems()
    {
        if (SelectedItems != null) return;
        SyncingSelection = true;
        SelectedItems = new ObservableCollection<object>();
        SyncingSelection = false;
    }

    private void ShowAwaited()
    {
        _anchorIndex = -1;
        var changed = _selectedSet.Count > 0;
        _selectedSet = [];
        SyncingSelection = true;
        SetCurrentValue(SelectedIndexProperty, -1);
        SyncBoundList([]);
        SyncingSelection = false;
        UpdateContainersSelection();
        if (changed)
        {
            RaiseSelectionChanged();
        }
    }

    private void SelectOnly(int index)
    {
        _anchorIndex = index;
        ApplySelection([Items[index]], index, writeBoundList: true);
    }

    private void ClearSelection()
    {
        _anchorIndex = -1;
        ApplySelection([], -1, writeBoundList: true);
    }

    private void ToggleAt(int index)
    {
        _anchorIndex = index;
        var item = Items[index];
        var items = SelectedItems?.Cast<object>().ToList() ?? [];
        if (_selectedSet.Contains(item)) items.Remove(item); else items.Add(item);
        var primary = items.Count > 0 ? IndexOfItem(items[^1]) : -1;
        ApplySelection(items, primary, writeBoundList: true);
    }

    private void SelectRangeTo(int index)
    {
        var lo = Math.Min(_anchorIndex, index);
        var hi = Math.Max(_anchorIndex, index);
        var items = new List<object>(hi - lo + 1);
        for (var i = lo; i <= hi; i++) items.Add(Items[i]);
        ApplySelection(items, index, writeBoundList: true);   // anchor stays put across a range drag
    }

    /// <summary>Automation's three: this item alone; this one as well; not this one - whatever the mode, which a click
    /// reads as toggle or replace.</summary>
    internal object ItemOf(ListBoxItem container)
    {
        var index = ItemContainerGenerator.IndexFromContainer(container);
        return index >= 0 ? Items[index] : null;
    }

    internal void SelectOnlyItem(object item)
    {
        var index = IndexOfItem(item);
        if (index >= 0) SelectOnly(index);
    }

    internal void AddItemToSelection(object item)
    {
        var index = IndexOfItem(item);
        if (index < 0 || _selectedSet.Contains(item)) return;

        if (SelectionMode == SelectionMode.Single && _selectedSet.Count > 0)
        {
            throw new InvalidOperationException("One item is selected here at a time; select it instead.");
        }

        ToggleAt(index);
    }

    internal void RemoveItemFromSelection(object item)
    {
        var index = IndexOfItem(item);
        if (index >= 0 && _selectedSet.Contains(item)) ToggleAt(index);
    }

    // A container was pressed -> change the selection per the current mode + keyboard modifiers (Extended).
    internal void SelectFromContainer(ListBoxItem container, InputModifiers modifiers = InputModifiers.None)
    {
        var index = ItemContainerGenerator.IndexFromContainer(container);
        if (index < 0) return;
        var ctrl = (modifiers & (InputModifiers.LeftControl | InputModifiers.RightControl)) != 0;
        var shift = (modifiers & (InputModifiers.LeftShift | InputModifiers.RightShift)) != 0;

        switch (SelectionMode)
        {
            case SelectionMode.Multiple:
                ToggleAt(index);
                break;
            case SelectionMode.Extended when shift && _anchorIndex >= 0:
                SelectRangeTo(index);
                break;
            case SelectionMode.Extended when ctrl:
                ToggleAt(index);
                break;
            default:   // Single, or Extended plain click
                SelectOnly(index);
                break;
        }
    }

    // The full selection set (not just the primary item) drives which containers show selected.
    protected override bool IsItemSelected(object item) => _selectedSet.Contains(item);

    // --- Container seam: ListBox hosts items in ListBoxItem containers --------------------------------------------

    protected internal override bool IsItemItsOwnContainer(object item) => item is ListBoxItem;

    protected internal override IUIComponent GetContainerForItem(object item)
    {
        var container = new ListBoxItem();
        // Into the Styles collection (a USER style), not AttachStyles: the theme is applied to the container on attach,
        // and ApplyCurrentTheme re-applies the Styles collection AFTER the theme - so the ItemContainerStyle overrides
        // the theme's default container style instead of being overwritten by it.
        if (ItemContainerStyle != null) container.Styles.Add(ItemContainerStyle);
        return container;
    }

    protected internal override void PrepareContainer(IUIComponent container, object item)
    {
        if (container is ListBoxItem listItem)
        {
            // An authored row carries its own content; only its SELECTION is the list's to state.
            if (!ReferenceEquals(listItem, item))
            {
                listItem.DataContext = item;
                listItem.ContentTemplate = ItemTemplate;
                listItem.ContentTemplateSelector = ItemTemplateSelector;
                listItem.Content = item;
            }

            listItem.IsSelected = IsItemSelected(item);   // recycled containers inherit the new item's selection state
            listItem.ForgetPress();
        }
        else
        {
            base.PrepareContainer(container, item);
        }
    }

    protected internal override void ClearContainer(IUIComponent container)
    {
        if (container is ListBoxItem listItem)
        {
            listItem.DataContext = null;
            listItem.IsSelected = false;
        }
        else
        {
            base.ClearContainer(container);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ListBoxAutomationPeer(this);
}
