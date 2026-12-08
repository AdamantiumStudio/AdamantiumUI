using System;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Controls.DataGrid;

// A record opened - as in a list or a tree: a double click on a cell that does not open for editing, or Enter on the
// active row while nothing is edited. Enter steps down the rows as before when nobody listens.
public partial class TreeDataGrid
{
    /// <summary>Runs on a double click on a read-only cell of a record's row, or Enter on the active row while nothing is
    /// edited, with the record as the parameter.</summary>
    public static readonly AdamantiumProperty ItemActivatedCommandProperty = AdamantiumProperty.Register(
        nameof(ItemActivatedCommand), typeof(ICommand), typeof(TreeDataGrid), new PropertyMetadata(null));

    public ICommand ItemActivatedCommand
    {
        get => GetValue<ICommand>(ItemActivatedCommandProperty);
        set => SetValue(ItemActivatedCommandProperty, value);
    }

    /// <summary>Raised on the same gesture, for whoever would rather have an event than a command.</summary>
    public event EventHandler<ItemActivatedEventArgs> ItemActivated;

    private bool ActivatesItems => ItemActivatedCommand != null || ItemActivated != null;

    // A double click: the cell opened for editing, or - read-only - its record opened; a third click opens nothing more.
    // An edit elsewhere the table refuses to finish keeps the key: nothing is opened over it.
    internal void DoubleClickFromRow(DataGridRow container, int column, int clickCount)
    {
        var index = ItemContainerGenerator.IndexFromContainer(container);
        var rows = Rows;
        if (index < 0 || rows == null || index >= rows.Count || column < 0 || column >= Columns.Count)
            return;

        if (!IsCellReadOnly(Columns[column], rows[index].Node))
            BeginEdit(index, column);
        else if (clickCount == 2 && (!IsEditing || CommitEdit()))
            ActivateRow(index);
    }

    // Enter with nothing edited and nothing being filled in the new row's strip, on the active row of a record.
    private bool ActivateOnEnter() =>
        !IsEditing && _emptyRow is not { IsFilling: true } && ActivatesItems && ActivateRow(ActiveRow);

    private bool ActivateRow(int index)
    {
        var rows = Rows;
        if (!ActivatesItems || rows == null || index < 0 || index >= rows.Count || rows[index].Node is DataGridGroup)
            return false;

        var item = rows[index].Node;
        ItemActivated?.Invoke(this, new ItemActivatedEventArgs(item));
        if (ItemActivatedCommand is { } command && command.CanExecute(item))
            command.Execute(item);

        return true;
    }
}
