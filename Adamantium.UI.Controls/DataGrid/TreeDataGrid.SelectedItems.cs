using System.Collections;
using System.Collections.Specialized;
using Adamantium.Core.Collections;
using Adamantium.UI.Core;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.DataGrid;

// SelectedItems: the records of the rows holding a selected cell, in row order - a group's caption and a details panel
// are no records. Two-way, as ListBox's: the grid keeps the collection in step with the selection, and a collection set,
// or changed, by the application selects those records' rows whole. A record it names that has no row yet - the source
// still filling - waits in the collection and is selected as its row comes, until the selection is changed some other
// way. A selected row taken away takes its record out with it.
public partial class TreeDataGrid
{
    public static readonly AdamantiumProperty SelectedItemsProperty = AdamantiumProperty.Register(nameof(SelectedItems),
        typeof(IList), typeof(TreeDataGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedItemsChanged));

    // More changes than this to the collection at once, and it is emptied and filled again: shifting a hundred thousand
    // records one place at a time, each with its own notice, costs seconds.
    private const int RefillAbove = 32;

    // Set while the application's records are being selected: the selection they make is theirs, not written back.
    private bool _selectingRecords;

    // Set while the selection only follows its rows - rows coming, going, built again: no choice of anyone's.
    private bool _followingRows;

    // The application's records that have no row yet: selected as their rows come.
    private HashSet<object> _awaitedRecords = new(ReferenceEqualityComparer.Instance);

    // Each record's first row, found once and kept until the rows change.
    private Dictionary<object, int> _recordRows;

    /// <summary>The records of the selected rows, in row order. Settable and two-way: a view-model's collection is kept
    /// in step as the user selects, and its own changes select those records' rows - use an
    /// <see cref="INotifyCollectionChanged"/> collection for that direction. A record named that has no row yet stays in
    /// the collection and is selected as its row comes, until the selection is changed otherwise. With none set, the
    /// grid makes its own the first time it is asked for.</summary>
    public IList SelectedItems
    {
        get
        {
            var items = GetValue<IList>(SelectedItemsProperty);
            if (items != null) return items;

            // Made as it is first asked for, and kept in step from then on: a selection nobody asks about - a whole
            // table of a hundred thousand rows - costs nothing. Below a binding set later, which replaces it.
            var nested = SyncingSelection;
            SyncingSelection = true;
            try
            {
                items = new TrackingCollection<object>(SelectedRecords());
                SetCurrentValue(SelectedItemsProperty, items);
            }
            finally
            {
                SyncingSelection = nested;
            }

            return items;
        }
        set => SetValue(SelectedItemsProperty, value);
    }

    private static void OnSelectedItemsChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var grid = (TreeDataGrid)a;
        grid.Follow(SelectedItemsProperty, e.NewValue as INotifyCollectionChanged, grid.OnSelectedItemsCollectionChanged);
        // The grid's own collection, made on demand, says nothing new.
        if (grid.SyncingSelection) return;
        grid.SelectRecords();
    }

    private void OnSelectedItemsCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (SyncingSelection) return;
        SelectRecords();
    }

    // The application's records selected, each its whole row; the last one with a row is where the keyboard goes. Those
    // with no row wait for it.
    private void SelectRecords()
    {
        _awaitedRecords = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var list = GetValue<IList>(SelectedItemsProperty);
        var rows = Rows;
        if (rows is not { Count: > 0 } || Columns.Count == 0)
        {
            foreach (var record in list ?? Array.Empty<object>())
            {
                if (record != null) _awaitedRecords.Add(record);
            }

            return;
        }

        var places = RecordRows();
        var chosen = new List<int>();
        var last = -1;
        foreach (var record in list ?? Array.Empty<object>())
        {
            if (record == null) continue;

            if (places.TryGetValue(record, out var row))
            {
                chosen.Add(row);
                last = row;
            }
            else
            {
                _awaitedRecords.Add(record);
            }
        }

        _selectingRecords = true;
        try
        {
            SelectedCells.SetRanges(WholeRows(chosen));
            ActiveRow = last;
            ActiveColumn = last >= 0 ? Math.Max(ActiveColumn, 0) : -1;
            _anchorRow = last;
            _anchorColumn = 0;
            RefreshCellSelectionVisuals();
        }
        finally
        {
            _selectingRecords = false;
        }

        // Twice over or out of row order, the collection is put right once the application's own change is over - not
        // inside it, where its collection cannot be changed.
        if (list == null) return;

        var held = Snapshot(list);
        if (!Holds(held, WantedInList(held, SelectedRecords()))) Dispatcher?.Loop?.Post(SyncSelectedItems);
    }

    // Rows come in: those of records waiting for them are selected as well.
    private bool SelectAwaitedIn(int index, int count)
    {
        var rows = Rows;
        if (_awaitedRecords.Count == 0 || rows == null || Columns.Count == 0) return false;

        var found = new List<int>();
        for (var row = Math.Max(index, 0); row < index + count && row < rows.Count; row++)
        {
            if (rows[row] is { IsDetails: false, Node: { } node and not DataGridGroup } && _awaitedRecords.Remove(node))
                found.Add(row);
        }

        if (found.Count == 0) return false;

        foreach (var range in WholeRows(found)) SelectedCells.Add(range);
        if (ActiveRow < 0) ActiveRow = found[^1];
        return true;
    }

    // The selection drawn again as it follows its rows: the application's records waiting for theirs keep waiting.
    private void RefreshFollowingRows()
    {
        _followingRows = true;
        try
        {
            RefreshCellSelectionVisuals();
        }
        finally
        {
            _followingRows = false;
        }
    }

    // Every record the collection names waits to be found in the rows - their places were forgotten.
    private void AwaitListedRecords()
    {
        foreach (var record in GetValue<IList>(SelectedItemsProperty) ?? Array.Empty<object>())
        {
            if (record != null) _awaitedRecords.Add(record);
        }
    }

    // Rows as whole-row ranges, those next to each other one run.
    private List<CellRange> WholeRows(List<int> rows)
    {
        rows.Sort();
        List<CellRange> ranges = [];
        var lastColumn = Columns.Count - 1;
        foreach (var row in rows)
        {
            if (ranges.Count > 0 && ranges[^1].LastRow >= row - 1)
            {
                if (ranges[^1].LastRow < row) ranges[^1] = new CellRange(ranges[^1].FirstRow, 0, row, lastColumn);
            }
            else
            {
                ranges.Add(new CellRange(row, 0, row, lastColumn));
            }
        }

        return ranges;
    }

    // Each record's first row - asked for again only after the rows changed.
    private Dictionary<object, int> RecordRows()
    {
        if (_recordRows != null) return _recordRows;

        var rows = Rows;
        var places = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        for (var row = 0; row < (rows?.Count ?? 0); row++)
        {
            if (rows[row] is { IsDetails: false, Node: { } node and not DataGridGroup }) places.TryAdd(node, row);
        }

        return _recordRows = places;
    }

    // The collection brought in step with the selection - only what changed is removed and added, so its observers see
    // the change itself; a large change empties it and fills it again. None yet, nobody has asked: nothing to keep.
    private void SyncSelectedItems()
    {
        if (_selectingRecords || GetValue<IList>(SelectedItemsProperty) is not { } list) return;

        // A selection changed by anyone - not just following its rows - is the choice now: nothing waits any more.
        if (!_followingRows) _awaitedRecords.Clear();

        // Read once: the collection itself is touched only where it changes - each read of a collection that locks costs.
        var held = new List<object>(Snapshot(list));
        var wanted = WantedInList(held, SelectedRecords());
        if (Holds(held, wanted)) return;

        var nested = SyncingSelection;
        SyncingSelection = true;
        try
        {
            var keep = new HashSet<object>(wanted, ReferenceEqualityComparer.Instance);
            var leaving = 0;
            foreach (var record in held)
            {
                if (record == null || !keep.Contains(record)) leaving++;
            }

            var coming = wanted.Count - (held.Count - leaving);
            if (leaving + Math.Max(coming, 0) > RefillAbove)
            {
                list.Clear();
                if (list is AdamantiumCollection<object> own) own.AddRange(wanted);
                else foreach (var record in wanted) list.Add(record);
                return;
            }

            // What is not wanted goes, and a record there twice keeps its first place only - from the end, so the places
            // still to go stay where they were.
            var kept = new HashSet<object>(ReferenceEqualityComparer.Instance);
            var going = new List<int>();
            for (var i = 0; i < held.Count; i++)
            {
                if (held[i] == null || !keep.Contains(held[i]) || !kept.Add(held[i])) going.Add(i);
            }

            for (var i = going.Count - 1; i >= 0; i--)
            {
                list.RemoveAt(going[i]);
                held.RemoveAt(going[i]);
            }

            // In order: each record put where it stands, moved there when it stands elsewhere.
            for (var i = 0; i < wanted.Count; i++)
            {
                var record = wanted[i];
                if (i < held.Count && ReferenceEquals(held[i], record)) continue;

                if (!kept.Add(record))
                {
                    var from = IndexOfFrom(held, record, i);
                    list.RemoveAt(from);
                    held.RemoveAt(from);
                }

                list.Insert(i, record);
                held.Insert(i, record);
            }
        }
        finally
        {
            SyncingSelection = nested;
        }
    }

    // What the collection should hold: the selected rows' records in row order, then those still waiting for their rows,
    // where they stand in it now.
    private List<object> WantedInList(IEnumerable list, List<object> records)
    {
        if (_awaitedRecords.Count == 0) return records;

        var wanted = new List<object>(records);
        var seen = new HashSet<object>(records, ReferenceEqualityComparer.Instance);
        foreach (var record in list)
        {
            if (record != null && _awaitedRecords.Contains(record) && seen.Add(record)) wanted.Add(record);
        }

        return wanted;
    }

    // The collection's items, copied out at once.
    private static object[] Snapshot(IList list)
    {
        var items = new object[list.Count];
        list.CopyTo(items, 0);
        return items;
    }

    // Whether the list already holds exactly these records, in this order.
    private static bool Holds(IReadOnlyList<object> list, List<object> records)
    {
        if (list.Count != records.Count) return false;

        for (var i = 0; i < records.Count; i++)
        {
            if (!ReferenceEquals(list[i], records[i])) return false;
        }

        return true;
    }

    // Where this very record stands in the list, from start on.
    private static int IndexOfFrom(List<object> list, object record, int start)
    {
        for (var i = start; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], record)) return i;
        }

        return -1;
    }

    // Each record of a row holding a selected cell, once, in row order.
    private List<object> SelectedRecords()
    {
        List<object> records = [];
        var rows = Rows;
        if (rows == null) return records;

        // The ranges' rows as runs, in order and joined where they meet: each row read once, however the ranges overlap.
        var runs = SelectedCells.Ranges
            .Select(range => (First: Math.Max(range.FirstRow, 0), Last: Math.Min(range.LastRow, rows.Count - 1)))
            .Where(run => run.First <= run.Last)
            .OrderBy(run => run.First)
            .ToList();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var next = 0;
        foreach (var (first, last) in runs)
        {
            for (var row = Math.Max(first, next); row <= last; row++)
            {
                if (rows[row] is { IsDetails: false, Node: { } node and not DataGridGroup } && seen.Add(node)) records.Add(node);
            }

            next = Math.Max(next, last + 1);
        }

        return records;
    }
}
