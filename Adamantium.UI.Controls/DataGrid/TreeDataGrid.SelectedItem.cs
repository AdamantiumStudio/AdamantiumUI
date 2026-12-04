namespace Adamantium.UI.Controls.DataGrid;

// SelectedItem by record. Set from code or a binding, it selects the record's row and brings it into view; null, or a
// record with no row, selects nothing. SelectedIndex set selects that row. Whatever selects a row - the pointer, the
// keyboard, a sort finding the rows again - writes back the record of the active row and its place, and says so by
// SelectionChanged; a selection emptied writes nothing back: the application's choice stays its own.
public partial class TreeDataGrid
{
    protected override void OnSelectedItemSet(object item)
    {
        var index = item == null ? -1 : IndexOfRecord(item);
        if (index >= 0)
        {
            SelectRecordAt(index);
            return;
        }

        if (!SelectedCells.IsEmpty)
        {
            SelectedCells.Clear();
            RefreshCellSelectionVisuals();
        }

        WriteSelection(-1, item);
    }

    protected override void OnSelectedIndexSet(int index)
    {
        var rows = Rows;
        if (rows != null && index >= 0 && index < rows.Count && rows[index].Node is not DataGridGroup)
            SelectRecordAt(index);
        else
            OnSelectedItemSet(null);
    }

    // An edit elsewhere goes in first, as for a click; refused, the selection stays and says so.
    private void SelectRecordAt(int index)
    {
        if (IsEditing && index != EditingRow && !CommitEdit())
        {
            SyncSelectedItem();
            return;
        }

        SelectRow(index);
        ScrollIntoView(index);
    }

    // The record of the active row - or of the selection's last row, the active one outside it - after any change of the
    // selection or the active cell; nothing written for a selection emptied.
    private void SyncSelectedItem()
    {
        var rows = Rows;
        var ranges = SelectedCells.Ranges;
        if (ranges.Count == 0 || rows == null)
            return;

        var index = ActiveRow >= 0 && SelectedCells.ContainsRow(ActiveRow) ? ActiveRow : ranges[^1].LastRow;
        if (index < 0 || index >= rows.Count || rows[index].Node is DataGridGroup)
            return;

        WriteSelection(index, rows[index].Node);
    }

    private void WriteSelection(int index, object record)
    {
        if (ReferenceEquals(record, SelectedItem) && index == SelectedIndex)
            return;

        var nested = SyncingSelection;
        SyncingSelection = true;
        try
        {
            SetCurrentValue(SelectedIndexProperty, index);
            SetCurrentValue(SelectedItemProperty, record);
        }
        finally
        {
            SyncingSelection = nested;
        }

        RaiseSelectionChanged();
    }

    // The row of this very record - not of one equal to it.
    private int IndexOfRecord(object record)
    {
        var rows = Rows;
        if (rows == null)
            return -1;

        for (var index = 0; index < rows.Count; index++)
        {
            if (ReferenceEquals(rows[index].Node, record))
                return index;
        }

        return -1;
    }
}
