using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

/// <summary>An <see cref="ItemsControl"/> with a primary selection (<see cref="SelectedItem"/>,
/// <see cref="SelectedIndex"/>), tracked by item and reflected onto containers via <see cref="ISelectable.IsSelected"/>.</summary>
public abstract class Selector : ItemsControl
{
    public static readonly AdamantiumProperty SelectedIndexProperty = AdamantiumProperty.Register(nameof(SelectedIndex),
        typeof(int), typeof(Selector),
        new PropertyMetadata(-1, PropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedIndexPropertyChanged));

    public static readonly AdamantiumProperty SelectedItemProperty = AdamantiumProperty.Register(nameof(SelectedItem),
        typeof(object), typeof(Selector),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedItemPropertyChanged));

    public static readonly AdamantiumProperty SelectedValueProperty = AdamantiumProperty.Register(nameof(SelectedValue),
        typeof(object), typeof(Selector),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedValuePropertyChanged));

    public static readonly AdamantiumProperty SelectedValuePathProperty = AdamantiumProperty.Register(
        nameof(SelectedValuePath), typeof(string), typeof(Selector),
        new PropertyMetadata(null, OnSelectedValuePathPropertyChanged));

    /// <summary>Guards the control's own writes to the selection properties from re-entering their change callbacks.</summary>
    protected bool SyncingSelection { get; set; }

    private object _selectedItemTracked;   // last item SelectSingle selected - change detection independent of DP write ordering
    private int _pendingIndex = -1;
    private bool _syncingValue;
    private bool _hasPendingValue;
    private object _pendingValue;

    /// <summary>Raised when the selection changes.</summary>
    public event EventHandler SelectionChanged;

    /// <summary>Index of the primary selected item, or -1 when nothing is selected.</summary>
    public int SelectedIndex
    {
        get => GetValue<int>(SelectedIndexProperty);
        set => SetValue(SelectedIndexProperty, value);
    }

    /// <summary>The primary selected item, or null when nothing is selected.</summary>
    public object SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    /// <summary>The value of the selected item: its property named by <see cref="SelectedValuePath"/>, or the item itself
    /// without one. Setting it selects the item whose value it is, so a view-model can hold a plain value while the
    /// items are pictures or models written in markup.</summary>
    public object SelectedValue
    {
        get => GetValue(SelectedValueProperty);
        set => SetValue(SelectedValueProperty, value);
    }

    /// <summary>The name of the property of an item that is its value; empty, the item is its own value.</summary>
    public string SelectedValuePath
    {
        get => GetValue<string>(SelectedValuePathProperty);
        set => SetValue(SelectedValuePathProperty, value);
    }

    private static void OnSelectedIndexPropertyChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var selector = (Selector)a;
        if (selector.SyncingSelection) return;   // our own write (ApplySelection / SelectSingle), not an external one
        selector.OnSelectedIndexSet((int)e.NewValue);
    }

    // Whoever wrote the item - the control itself or the outside - its value follows.
    private static void OnSelectedItemPropertyChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var selector = (Selector)a;
        selector.ShowValueOf(e.NewValue);
        if (selector.SyncingSelection) return;
        selector.OnSelectedItemSet(e.NewValue);
    }

    private static void OnSelectedValuePropertyChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var selector = (Selector)a;
        if (selector._syncingValue) return;
        selector.SelectValue(e.NewValue);
    }

    private static void OnSelectedValuePathPropertyChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var selector = (Selector)a;
        selector._readValue = e.NewValue is string { Length: > 0 } path ? TreeChildResolver.ForValuePath(path) : null;
        if (selector.SelectedItem != null)
        {
            selector.ShowValueOf(selector.SelectedItem);
        }
        else if (selector.SelectedValue != null)
        {
            selector.SelectValue(selector.SelectedValue);
        }
    }

    private void ShowValueOf(object item)
    {
        if (_syncingValue) return;

        _syncingValue = true;
        try
        {
            SetCurrentValue(SelectedValueProperty, ValueOf(item));
        }
        finally
        {
            _syncingValue = false;
        }
    }

    /// <summary>Selects the item whose value this is, even when <see cref="SelectedValue"/> already says so - the items
    /// may have been replaced under it. A value named before the items existed waits for them.</summary>
    internal void SelectValue(object value)
    {
        var index = IndexOfValue(value);
        var item = index >= 0 ? Items[index] : value != null ? HiddenItemOf(value) : null;
        if (item == null && value != null && ItemsAreArriving)
        {
            _pendingValue = value;
            _hasPendingValue = true;
            return;
        }

        _hasPendingValue = false;
        _pendingValue = null;
        _syncingValue = true;
        try
        {
            SetCurrentValue(SelectedItemProperty, item);
        }
        finally
        {
            _syncingValue = false;
        }

        if (SelectedItem != null)
        {
            ShowValueOf(SelectedItem);
        }
    }

    /// <summary>The item whose value this is among those that can be selected though not shown; null for none.</summary>
    private protected virtual object HiddenItemOf(object value) => null;

    private Func<object, object> _readValue;

    private protected TypedSearch Typed { get; } = new();

    /// <summary>The item the letters typed lead to past another, by the text its row shows; -1 for none.</summary>
    private protected int FindTyped(string text, int from)
    {
        using var rows = new TemplateTextReader(this);
        return Typed.Find(text, from, Items.Count, at => SearchTextOf(Items[at], rows), IsSelectable);
    }

    /// <summary>Whether the item at an index can be chosen by the user.</summary>
    private protected virtual bool IsSelectable(int index) => true;

    /// <summary>The next item that can be chosen past an index, a step at a time; -1 for none.</summary>
    private protected int NextSelectable(int from, int delta)
    {
        for (var index = from + delta; index >= 0 && index < Items.Count; index += delta)
        {
            if (IsSelectable(index)) return index;
        }

        return -1;
    }

    /// <summary>The item at an index, or the first past it, a step at a time, that can be chosen; -1 for none.</summary>
    private protected int NearestSelectable(int index, int delta) =>
        IsSelectable(index) ? index : NextSelectable(index, delta);

    /// <summary>The index as far from another as the list shows at once, in the same column of a grid.</summary>
    private protected int PageAway(int from, int direction)
    {
        var last = Items.Count - 1;
        var viewer = ItemsHostPanel?.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault();
        if (viewer == null || ItemsHostPanel is not VirtualizingPanel panel || !panel.TryGetItemRect(from, out var start))
        {
            return Math.Clamp(from + direction * 10, 0, last);
        }

        var isSideways = viewer.ExtentSize.Width > viewer.ViewportSize.Width &&
                         viewer.ExtentSize.Height <= viewer.ViewportSize.Height;
        var room = isSideways ? viewer.ViewportSize.Width - start.Width : viewer.ViewportSize.Height - start.Height;
        var landed = from;
        for (var at = from + direction; at >= 0 && at <= last && panel.TryGetItemRect(at, out var place); at += direction)
        {
            var away = Math.Abs(isSideways ? place.X - start.X : place.Y - start.Y);
            if (away > room + 0.5) break;

            var aside = Math.Abs(isSideways ? place.Y - start.Y : place.X - start.X);
            if (aside < 0.5) landed = at;
        }

        return landed == from ? Math.Clamp(from + direction, 0, last) : landed;
    }

    private protected object ValueOf(object item) => _readValue == null || item == null ? item : _readValue(item);

    /// <summary>The index of the item whose value this is, or -1.</summary>
    protected int IndexOfValue(object value)
    {
        if (Items == null) return -1;
        for (var i = 0; i < Items.Count; i++)
        {
            if (Equals(ValueOf(Items[i]), value)) return i;
        }

        return -1;
    }

    /// <summary>SelectedIndex was set from OUTSIDE (binding / code). Default = single-select that index.
    /// <para>An index named while the items are still empty is REMEMBERED, not discarded: a drop-down filled and
    /// selected in one breath (its list assigned, then its choice) would otherwise come up blank, because the choice
    /// was made against a collection that had not arrived yet.</para></summary>
    protected virtual void OnSelectedIndexSet(int index)
    {
        if (index >= 0 && (Items.Count == 0 || index >= Items.Count && Items.IsCatchingUp))
        {
            _pendingIndex = index;
            return;
        }

        _pendingIndex = -1;
        SelectSingle(index);
    }

    protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e)
    {
        base.OnItemsChanged(e);

        if (_hasPendingValue && IndexOfValue(_pendingValue) >= 0)
        {
            SelectValue(_pendingValue);
        }

        if (_pendingIndex < 0 || _pendingIndex >= Items.Count) return;

        var index = _pendingIndex;
        _pendingIndex = -1;
        SelectSingle(index);
    }

    /// <summary>A selection named before its item is among the items. Bindings are established before an ItemsSource has
    /// produced anything, and a view-model that replaces its items names the new choice as it does - either way the
    /// choice is stated while the items it is among have not arrived - and discarding it there does not merely lose it:
    /// the discard is written BACK through a TwoWay binding, so the source loses its own choice and whatever ends up
    /// first wins instead.</summary>
    private object _pendingSelection;

    /// <summary>Whether the items a choice names may still be on their way: none have come yet, or the source changed on
    /// another thread - a view-model filling it on the dispatcher while the list lives on the loop - and those changes
    /// wait to come. A choice made then waits for its item instead of being discarded.</summary>
    private bool ItemsAreArriving => Items.Count == 0 || Items.IsCatchingUp;

    /// <summary>SelectedItem was set from OUTSIDE (binding / code). Default = single-select that item.</summary>
    protected virtual void OnSelectedItemSet(object item)
    {
        var index = IndexOfItem(item);

        // Named, but not here yet - remember it and write nothing: nothing has been decided.
        if (index < 0 && item != null && ItemsAreArriving)
        {
            _pendingSelection = item;
            return;
        }

        _pendingSelection = null;
        SelectSingle(index);
    }

    /// <summary>Keeps <paramref name="item"/>, not among the items yet, as the choice to make once it arrives - for a
    /// selector that takes the waiting choice when its items change (<see cref="TakePendingSelectionIndex"/>) and shows
    /// nothing chosen meanwhile.</summary>
    protected void AwaitSelection(object item) => _pendingSelection = item;

    /// <summary>Whether a chosen item waits to be among the items; any other choice made meanwhile drops it.</summary>
    protected bool AwaitsSelection => _pendingSelection != null;

    /// <summary>Another choice was made while one waited for its item: the waiting one is given up.</summary>
    protected void ForgetAwaitedSelection() => _pendingSelection = null;

    /// <summary>The index of a selection named before the items existed, now that they have arrived - or -1 if there was
    /// none, or the named item is still not among them. Consumed on success, so it answers once.</summary>
    protected int TakePendingSelectionIndex()
    {
        if (_pendingSelection == null) return -1;

        var index = IndexOfItem(_pendingSelection);
        if (index >= 0) _pendingSelection = null;
        return index;
    }

    /// <summary>Makes exactly <paramref name="index"/> the selection (or clears it when out of range), writes the primary
    /// selection properties (guarded), reflects onto the containers, and raises <see cref="SelectionChanged"/> on change.</summary>
    protected void SelectSingle(int index)
    {
        if (index < 0 || index >= Items.Count) index = -1;
        SelectSingle(index, index >= 0 ? Items[index] : null);
    }

    /// <summary>Makes <paramref name="item"/> the selection though it is not among the items shown: it has no index.</summary>
    protected void SelectHidden(object item) => SelectSingle(-1, item);

    private void SelectSingle(int index, object item)
    {
        _pendingSelection = null;
        // Compare against our own tracked selection, NOT SelectedIndex/SelectedItem: when this runs from a property
        // callback the DP value is ALREADY updated, so a SelectedIndex==index check would always read "unchanged".
        SetSelectedProperties(ref index, ref item);
        var changed = !Equals(item, _selectedItemTracked);
        _selectedItemTracked = item;
        UpdateContainersSelection();
        if (changed) RaiseSelectionChanged();
    }

    private int _choice;

    /// <summary>Writes SelectedIndex/SelectedItem via SetCurrentValue, without re-triggering the external-change
    /// callbacks or masking a binding. A source bound to them may answer - refuse the choice, name another, change the
    /// items: <paramref name="index"/> and <paramref name="item"/> come back as what is selected then. The answer is
    /// taken as it is and not put to the source again: one that never agrees would be asked forever.</summary>
    protected void SetSelectedProperties(ref int index, ref object item)
    {
        var choice = ++_choice;
        var nested = SyncingSelection;
        SyncingSelection = true;
        try
        {
            SetCurrentValue(SelectedIndexProperty, index);
            // Moved by the source itself, and not by a selection made again as it changed the items.
            if (SelectedIndex != index && choice == _choice)
            {
                index = SelectedIndex >= 0 && SelectedIndex < Items.Count ? SelectedIndex : -1;
                item = index >= 0 ? Items[index] : null;
            }

            SetCurrentValue(SelectedItemProperty, item);
            var answered = SelectedItem;
            if (Equals(answered, item) && (item == null || index >= 0 && index < Items.Count && Equals(Items[index], item)))
            {
                SetCurrentValue(SelectedIndexProperty, index);
                return;
            }

            index = IndexOfItem(answered);
            item = index >= 0 || answered != null && IsHiddenItem(answered) ? answered : null;
            if (item == null && answered != null)
            {
                // Named, and not here: it may be coming, or it is gone, and nothing is selected.
                if (ItemsAreArriving)
                    _pendingSelection = answered;
                else
                    SetCurrentValue(SelectedItemProperty, null);
            }

            SetCurrentValue(SelectedIndexProperty, index);
        }
        finally
        {
            SyncingSelection = nested;
        }
    }

    /// <summary>Whether this can be selected though it is not among the items shown.</summary>
    private protected virtual bool IsHiddenItem(object item) => false;

    protected void RaiseSelectionChanged() => SelectionChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Whether an item is part of the current selection. Base = the single primary item; ListBox widens it.</summary>
    protected virtual bool IsItemSelected(object item) => Equals(item, SelectedItem);

    /// <summary>Reflects the current selection onto every realized container.</summary>
    protected void UpdateContainersSelection()
    {
        // The base ctor seeds each property with its default and fires its changed callback, so a selection callback can
        // run during construction - before ItemsControl's ctor has created the generator. Nothing to reflect yet.
        if (ItemContainerGenerator == null) return;

        foreach (var (container, item) in RealizedContainers())
        {
            if (container is ISelectable selectable) selectable.IsSelected = IsItemSelected(item);
        }
    }

    /// <summary>Every realized container, with the item it stands for. Virtual because a control may lay its items out
    /// in MORE THAN ONE list - a tab strip keeps pinned tabs in a row of their own, realized by that row's generator -
    /// and a selection that only reached this control's own generator would light up nothing there.</summary>
    protected virtual IEnumerable<(IUIComponent Container, object Item)> RealizedContainers()
    {
        foreach (var index in ItemContainerGenerator.RealizedIndices.ToList())
        {
            // An index the item list no longer has: the realized set can be a step behind the collection (an item was
            // removed and the generator has not been told yet), and there is nothing to reflect onto a container that
            // stands for nothing. It used to read straight through and take the whole app down on a closed tab.
            if (index < 0 || index >= Items.Count) continue;

            if (ItemContainerGenerator.ContainerFromIndex(index) is { } container) yield return (container, Items[index]);
        }
    }

    /// <summary>Reflects the selection onto ONE container - called from a subclass's PrepareContainer so a new or recycled
    /// container inherits the right state on (re)bind.</summary>
    protected void ApplyContainerSelection(IUIComponent container, object item)
    {
        if (container is ISelectable selectable) selectable.IsSelected = IsItemSelected(item);
    }

    protected int IndexOfItem(object item)
    {
        if (item == null || Items == null) return -1;
        for (var i = 0; i < Items.Count; i++)
            if (Equals(Items[i], item)) return i;
        return -1;
    }
}
