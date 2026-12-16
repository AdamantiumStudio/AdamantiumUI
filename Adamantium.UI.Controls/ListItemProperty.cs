using System.Collections;

namespace Adamantium.UI.Controls;

/// <summary>One item of a list line: its kind chosen as an object line's is, and taken out of the list instead of made
/// nothing.</summary>
public class ListItemProperty : ObjectProperty
{
    private readonly ListProperty _line;
    private readonly IList _list;
    private readonly int _index;
    private ObjectKind _removal;

    /// <param name="line">The list's line: a back-reference, because taking the item out changes the list it lines up,
    /// which is read again only through it.</param>
    /// <param name="list">The list the item stands in, which taking it out changes.</param>
    /// <param name="index">Where it stands.</param>
    public ListItemProperty(ListProperty line, IList list, int index)
    {
        _line = line;
        _list = list;
        _index = index;
    }

    protected override ObjectKind MakeEmptyChoice(PropertyGrid grid) =>
        _removal = new ObjectKind(grid.RemoveText, null, current => current);

    protected internal override bool CanWriteInto(object current, object edited) =>
        ReferenceEquals(edited, _removal) && _index < _list.Count && ReferenceEquals(_list[_index], current);

    protected internal override bool WriteInto(object current, object edited)
    {
        if (!CanWriteInto(current, edited))
        {
            return false;
        }

        _list.RemoveAt(_index);
        _line.MeetValue(_list);
        return true;
    }
}
