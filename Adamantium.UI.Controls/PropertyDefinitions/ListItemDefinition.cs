using System;
using System.Collections;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI.Controls;

/// <summary>One item of a list line: its kind chosen as an object line's is, and taken out of the list instead of made
/// nothing.</summary>
public class ListItemDefinition : ObjectDefinition
{
    private readonly ListDefinition _line;
    private readonly int _index;
    private ObjectKind _removal;

    /// <param name="line">The list's line: a back-reference, because taking the item out changes the list it lines up,
    /// which is read again only through it.</param>
    /// <param name="list">The list the item stands in, which taking it out changes.</param>
    /// <param name="index">Where it stands.</param>
    public ListItemDefinition(ListDefinition line, IList list, int index)
    {
        _line = line;
        List = list;
        _index = index;
    }

    /// <summary>The list the item stands in: another one once the property holds another.</summary>
    internal IList List { get; set; }

    protected override ObjectKind MakeEmptyChoice(PropertyGrid grid) =>
        _removal = new ObjectKind(grid.RemoveText, null, current => current);

    protected internal override bool CanWriteInto(object current, object edited) =>
        ReferenceEquals(edited, _removal) && _index < List.Count && ReferenceEquals(List[_index], current);

    protected internal override bool WriteInto(object current, object edited)
    {
        if (!CanWriteInto(current, edited))
        {
            return false;
        }

        List.RemoveAt(_index);
        _line.MeetValue(List);
        return true;
    }

    internal override bool WriteOn(object owner, BindingBase binding, object edited, Type type)
    {
        if (!ReferenceEquals(edited, _removal))
        {
            return base.WriteOn(owner, binding, edited, type);
        }

        // Out of the list this item's path indexes.
        if (binding is not Binding { Path.Path: { } path }
            || BoundValue.ReadOnce(owner, new Binding(path[..path.LastIndexOf('[')])) is not IList list
            || _index >= list.Count)
        {
            return false;
        }

        list.RemoveAt(_index);
        return true;
    }
}
