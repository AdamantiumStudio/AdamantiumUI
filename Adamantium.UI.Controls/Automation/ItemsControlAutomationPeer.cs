using System.Collections.Generic;
using System.Globalization;
using Adamantium.Localization;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Resources;

namespace Adamantium.UI.Controls.Automation;

/// <summary>The peer of an items control whose children are its items, in their order: each item's element where it
/// has one, and where it has none yet - a row a virtualizing list has not made, the list of a closed drop-down - an
/// <see cref="ItemAutomationPeer"/> that stands for it. Its template's own parts are not among them.</summary>
public class ItemsControlAutomationPeer : UIComponentAutomationPeer
{
    /// <summary>The peer of the items control <paramref name="item"/> is an item container of, found up the logical tree
    /// - which reaches the control from a popup too, where the visual tree stops at the popup's card.</summary>
    public static ItemsControlAutomationPeer OwnerOf(IUIComponent item)
    {
        foreach (var ancestor in item.GetLogicalAncestors())
        {
            var itemsControl = ancestor as ItemsControl ?? ancestor.TemplatedParent as ItemsControl;
            if (itemsControl?.GetAutomationPeer() is ItemsControlAutomationPeer peer)
            {
                return peer;
            }
        }

        return null;
    }

    private Dictionary<object, ItemAutomationPeer> _itemPeers = new(ReferenceEqualityComparer.Instance);
    private Dictionary<object, ItemAutomationPeer> _peersInUse = new(ReferenceEqualityComparer.Instance);
    private ScrollViewerAutomationPeer _scroll;

    public ItemsControlAutomationPeer(ItemsControl owner) : base(owner)
    {
    }

    /// <summary>What an item is to automation while it has no element of its own.</summary>
    protected virtual AutomationControlType ItemControlType => AutomationControlType.ListItem;

    /// <summary>Whether an item shown that has no peer of its own, as a grid of boxes in a ribbon's group, stands for
    /// the elements in it rather than for one item: for a control whose items are not picked one at a time.</summary>
    protected virtual bool ShowsWhatPanelsHold => false;

    /// <summary>Scrolls through the scroll viewer of its own template that holds its items, when it has one.</summary>
    public override object GetPattern(PatternId pattern) =>
        pattern == PatternId.Scroll ? ScrollOfItems() : base.GetPattern(pattern);

    private IScrollProvider ScrollOfItems()
    {
        for (var node = ((ItemsControl)Owner).ItemsHostPanel?.VisualParent; node != null && node != Owner; node = node.VisualParent)
        {
            if (node is ScrollViewer viewer)
            {
                if (_scroll?.Owner != viewer)
                {
                    _scroll = new ScrollViewerAutomationPeer(viewer);
                }

                return _scroll;
            }
        }

        return null;
    }

    protected override IReadOnlyList<AutomationPeer> ChildrenCore()
    {
        var owner = (ItemsControl)Owner;
        var children = new List<AutomationPeer>(owner.Items.Count);
        var places = owner.GroupHeaderPlaces;
        var place = 0;
        for (var index = 0; index < owner.Items.Count; index++)
        {
            // A group's header, made, before the group's first item: the list reads as it shows.
            for (; place < places.Count && places[place].BeforeItem <= index; place++)
            {
                if (owner.GroupHeaderGenerator.HeaderAt(place)?.GetAutomationPeer() is { } header)
                {
                    children.Add(header);
                }
            }

            // ...and nothing of a folded group but its header.
            if (place > 0 && !places[place - 1].IsExpanded)
            {
                continue;
            }

            var item = owner.Items[index];
            var container = ContainerAt(index) ?? item as UIComponent;
            if (container?.GetAutomationPeer() is { } peer)
            {
                children.Add(peer);
            }
            else if (ShowsWhatPanelsHold && container?.VisualParent != null)
            {
                Collect(container, children);
            }
            else
            {
                children.Add(PeerFor(item));
            }
        }

        (_itemPeers, _peersInUse) = (_peersInUse, _itemPeers);
        _peersInUse.Clear();
        return children;
    }

    /// <summary>What an item with no element is called: by default the item as text, and nothing for an item with no text
    /// of its own - the name of its class is not a name.</summary>
    protected internal virtual string NameOfItem(object item) => item switch
    {
        null => string.Empty,
        _ when Owner is ItemsControl list && list.TryGetShownMember(item, out var member) =>
            Convert.ToString(member, Languages.Culture) ?? string.Empty,
        string text => text,
        _ when item.GetType().GetMethod(nameof(ToString), Type.EmptyTypes)?.DeclaringType == typeof(object) => string.Empty,
        _ => item.ToString()
    };

    /// <summary>The automation id of an item with no element; none by default - the same item may stand in a closed
    /// menu while its element shows elsewhere, and one id must not find both.</summary>
    protected internal virtual string AutomationIdOfItem(object item) => string.Empty;

    /// <summary>The automation id the item container style would give an item's element - a binding there read on the
    /// item - for a control whose unmade items are the same ones it shows, made later.</summary>
    protected string AutomationIdFromContainerStyle(object item) =>
        FromContainerStyle(item, AutomationProperties.AutomationIdProperty);

    /// <summary>The name the item container style would give an item's element - a binding there read on the item; empty
    /// when the style names none.</summary>
    protected string NameFromContainerStyle(object item) => FromContainerStyle(item, AutomationProperties.NameProperty);

    private string FromContainerStyle(object item, AdamantiumProperty property)
    {
        if (((ItemsControl)Owner).ItemContainerStyle is not { } style)
        {
            return string.Empty;
        }

        foreach (var setter in style.Setters)
        {
            if (setter is not Setter { Property: { } path } declared ||
                AdamantiumPropertyMap.ResolveProperty(typeof(UIComponent), path) != property)
            {
                continue;
            }

            if (declared.Value is not BindingBase binding)
            {
                return declared.Value as string ?? string.Empty;
            }

            return TextOfBinding(item, binding);
        }

        return string.Empty;
    }

    /// <summary>What a binding reads as text on an item, as the item's element would show it.</summary>
    protected static string TextOfBinding(object item, BindingBase binding)
    {
        // The item is the data its element would have: a binding nested in another - a phrase's key - reads it there.
        var probe = new BoundValue { DataContext = item };
        probe.PointAt(item, binding);
        // As text, as the element's string property would take it - through its format, when it has one: a number or a
        // phrase object names it too.
        var value = probe.Value;
        probe.Release();
        if (value != null && binding.StringFormat is { Length: > 0 } format)
        {
            return string.Format(CultureInfo.CurrentCulture, format, value);
        }

        return value?.ToString() ?? string.Empty;
    }

    /// <summary>Whether an item with no element is selected; false when the control does not select.</summary>
    protected internal virtual bool IsItemSelected(object item) => Owner switch
    {
        ListBox list => list.SelectedItems?.Contains(item) == true,
        Selector selector => Equals(selector.SelectedItem, item),
        _ => false
    };

    /// <summary>Whether the control selects its items at all.</summary>
    protected internal virtual bool CanSelectItems => Owner is Selector;

    /// <summary>Makes an item with no element the selected one, as the control's own selection would.</summary>
    protected internal virtual void SelectItem(object item) => Owner.SetCurrentValue(Selector.SelectedItemProperty, item);

    /// <summary>Adds an item with no element to what is selected, leaving the rest - where the control selects many.
    /// </summary>
    protected internal virtual void AddItemToSelection(object item)
    {
        if (Owner is ListBox list)
        {
            list.AddItemToSelection(item);
        }
        else if (!IsItemSelected(item))
        {
            throw new InvalidOperationException("One item is selected here at a time; select it instead.");
        }
    }

    /// <summary>Takes an item with no element out of what is selected, leaving the rest.</summary>
    protected internal virtual void RemoveItemFromSelection(object item)
    {
        if (Owner is ListBox list)
        {
            list.RemoveItemFromSelection(item);
        }
        else if (IsItemSelected(item))
        {
            throw new InvalidOperationException("Something is always selected here; select another item instead.");
        }
    }

    /// <summary>Scrolls until an item is in view, making its element.</summary>
    protected internal virtual void ScrollItemIntoView(object item) => ((ItemsControl)Owner).ScrollIntoView(item);

    /// <summary>The element made for item <paramref name="index"/>, or null while it has none. By default the one its own
    /// generator made; a control whose template lists the items itself says where to look.</summary>
    protected virtual UIComponent ContainerAt(int index) =>
        ((ItemsControl)Owner).ItemContainerGenerator.ContainerFromIndex(index) as UIComponent;

    /// <summary>Makes the stand-in for an item with no element.</summary>
    protected virtual ItemAutomationPeer CreateItemPeer(object item) => new(this, item, ItemControlType);

    private AutomationPeer PeerFor(object item)
    {
        if (item == null)
        {
            return CreateItemPeer(null);
        }

        if (!_peersInUse.TryGetValue(item, out var peer) && !_itemPeers.TryGetValue(item, out peer))
        {
            peer = CreateItemPeer(item);
        }

        _peersInUse[item] = peer;
        return peer;
    }
}
