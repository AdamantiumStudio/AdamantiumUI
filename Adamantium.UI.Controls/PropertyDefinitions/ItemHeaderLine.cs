using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

// The line that carries ONE item's name inside an ItemsDefinition, and the button beside it: the name read off the item
// by the list's ItemHeader, the button the list's - given again by the list whenever it changes.
internal sealed class ItemHeaderLine : PropertyDefinition
{
    // What the list's ItemHeader reads off the item. The header says it, or the item's place in the list while it reads
    // nothing - a place counted again by every pass, the name followed as the item changes it.
    private static readonly AdamantiumProperty ItemNameProperty = AdamantiumProperty.Register("ItemName", typeof(object),
        typeof(ItemHeaderLine), new PropertyMetadata(null, OnNameChanged));

    private int _number;

    public ItemHeaderLine(ItemsDefinition list, object item)
    {
        DataContext = item;
        Inspected = item;

        if (list.ItemHeader is { } heading) SetBinding(ItemNameProperty, (BindingBase)heading.Clone());

        TakeButton(list);
    }

    /// <summary>Its place in the list, from 1.</summary>
    public int Number
    {
        get => _number;
        set
        {
            if (_number == value) return;

            _number = value;
            ShowName();
        }
    }

    private static void OnNameChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        (component as ItemHeaderLine)?.ShowName();

    private void ShowName() => Header = GetValue(ItemNameProperty) ?? (_number > 0 ? _number.ToString() : null);

    // Before the grid hears the line: a heading made with its button asks for no second pass.
    private void TakeButton(ItemsDefinition list)
    {
        ShowActionButton = list.ItemAction != null;
        ActionCommand = list.ItemAction;
        ActionIcon = list.ItemActionIcon;
        ActionTip = list.ItemActionTip;
    }
}
