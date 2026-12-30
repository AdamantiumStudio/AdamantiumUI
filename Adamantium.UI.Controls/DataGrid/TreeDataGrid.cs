using System.Collections;
using System.Collections.Specialized;
using System.Text;
using Adamantium.Core.Commands;
using Adamantium.MVVM;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls.DataGrid;

/// <summary>A table whose rows may have children. A flat table is the degenerate case - no child path, every row at
/// depth 0 - which is why this is one control and not two. Expanding a branch puts its children in as one range edit.
/// </summary>
public partial class TreeDataGrid : Selector
{
    private DataGridColumn _editedColumn;
    private bool _reorderingColumns;
    // While the grid writes a record's IsExpandedPath member: its change heard back is the grid's own.
    private bool _writingRecord;

    static TreeDataGrid()
    {
        FocusableProperty.OverrideMetadata(typeof(TreeDataGrid), new PropertyMetadata(true));
    }

    public TreeDataGrid()
    {
        FindCommand = new AdamantiumCommand<string>(Find);
        FindPreviousCommand = new AdamantiumCommand<string>(FindPrevious);
        ExportCommand = new AdamantiumAsyncCommand<string>((name, _) => ExportToFileAsync(name),
            _ => FileDialog.IsAvailable);
        Columns.CollectionChanged += OnColumnsChanged;
        GroupDescriptions.CollectionChanged += OnGroupDescriptionsChanged;
        SortDescriptions.CollectionChanged += OnSortDescriptionsChanged;
        AddHandler(Keyboard.TextInputEvent, new TextInputEventHandler(OnTextInput));
        RebuildFlattener();
    }

    /// <summary>The columns, in display order.</summary>
    public DataGridColumns Columns { get; } = new();

    /// <summary>How many bands the zebra has; 0 (the default) turns it off. The band a row falls in is its index in the
    /// FLAT list modulo this - see <see cref="DataGridRow.AlternationIndex"/> for why it cannot come from the container.</summary>
    public static readonly AdamantiumProperty AlternationCountProperty = AdamantiumProperty.Register(
        nameof(AlternationCount), typeof(Int32), typeof(TreeDataGrid),
        new PropertyMetadata(0, PropertyMetadataOptions.AffectsRender, OnAlternationCountChanged));

    // The band is worked out when a row is BOUND, so changing the count reaches nothing that already exists. Re-bind the
    // realized rows, or the setting appears to do nothing until they happen to be recycled.
    private static void OnAlternationCountChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e) =>
        (d as TreeDataGrid)?.RefreshRealizedRows();

    /// <summary>What the tinted bands are painted with, or null to leave it to the theme. Set here it applies to every
    /// band but the first, which is the one left showing the grid's own surface.</summary>
    public static readonly AdamantiumProperty AlternationBrushProperty = AdamantiumProperty.Register(
        nameof(AlternationBrush), typeof(Brush), typeof(TreeDataGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender, OnAlternationCountChanged));

    public Brush AlternationBrush
    {
        get => GetValue<Brush>(AlternationBrushProperty);
        set => SetValue(AlternationBrushProperty, value);
    }

    /// <summary>Which rules the table draws between its cells. Both by default, as every table this one is measured
    /// against does - a grid that cannot draw its own lines is not a grid.</summary>
    public static readonly AdamantiumProperty GridLinesVisibilityProperty = AdamantiumProperty.Register(
        nameof(GridLinesVisibility), typeof(DataGridGridLines), typeof(TreeDataGrid),
        new PropertyMetadata(DataGridGridLines.All, PropertyMetadataOptions.AffectsRender, OnGridLinesChanged));

    /// <summary>What the rules are painted with, or null to leave it to the theme. ONE brush for both directions: the
    /// rules ride on the cell's own border, and a border has one brush. Two would have to be two elements per cell,
    /// which measured a third of everything the table drew - too much for a color nobody asked to split.</summary>
    public static readonly AdamantiumProperty GridLinesBrushProperty = AdamantiumProperty.Register(
        nameof(GridLinesBrush), typeof(Brush), typeof(TreeDataGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender, OnGridLinesChanged));

    public DataGridGridLines GridLinesVisibility
    {
        get => GetValue<DataGridGridLines>(GridLinesVisibilityProperty);
        set => SetValue(GridLinesVisibilityProperty, value);
    }

    public Brush GridLinesBrush
    {
        get => GetValue<Brush>(GridLinesBrushProperty);
        set => SetValue(GridLinesBrushProperty, value);
    }

    /// <summary>What marks where a dragged column would land, or null to fall back to the table's own edge color. The
    /// theme names the accent: a reorder that says nothing until the column has already moved is a gesture the user has
    /// to perform twice to understand.</summary>
    public static readonly AdamantiumProperty DropIndicatorBrushProperty = AdamantiumProperty.Register(
        nameof(DropIndicatorBrush), typeof(Brush), typeof(TreeDataGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender));

    public Brush DropIndicatorBrush
    {
        get => GetValue<Brush>(DropIndicatorBrushProperty);
        set => SetValue(DropIndicatorBrushProperty, value);
    }

    /// <summary>Marks where a dragged column would land, from the header band down through the rows: what the user is
    /// aiming at is a place among the DATA, not a place in the strip. It lives in the grid's template rather than in the
    /// header presenter for exactly that reason - the strip cannot draw outside itself.</summary>
    internal void ShowDropIndicator(double at)
    {
        if (_dropIndicator == null) return;

        var width = double.IsNaN(_dropIndicator.Width) ? 2 : _dropIndicator.Width;
        _dropIndicator.Margin = new Thickness(at - width / 2, 0, 0, 0);
        _dropIndicator.Visibility = Visibility.Visible;
    }

    internal void HideDropIndicator()
    {
        if (_dropIndicator != null) _dropIndicator.Visibility = Visibility.Collapsed;
    }

    /// <summary>Whether a cell that cannot be edited looks so - the theme's faint wash. Off where nothing in the table is
    /// meant to be edited but a few cells, a value card say: the cells still cannot be edited, they only do not look
    /// apart. On by default.</summary>
    public static readonly AdamantiumProperty MarksReadOnlyCellsProperty = AdamantiumProperty.Register(
        nameof(MarksReadOnlyCells), typeof(bool), typeof(TreeDataGrid),
        new PropertyMetadata(true, PropertyMetadataOptions.AffectsRender, OnGridLinesChanged));

    public bool MarksReadOnlyCells
    {
        get => GetValue<bool>(MarksReadOnlyCellsProperty);
        set => SetValue(MarksReadOnlyCellsProperty, value);
    }

    /// <summary>Whether cells draw the rule down their right edge.</summary>
    internal bool ShowsVerticalLines => (GridLinesVisibility & DataGridGridLines.Vertical) != 0;

    /// <summary>Whether cells draw the rule under themselves.</summary>
    internal bool ShowsHorizontalLines => (GridLinesVisibility & DataGridGridLines.Horizontal) != 0;

    // A cell reads these when it is BOUND, and the header strip when it syncs - so a change reaches neither until
    // something makes them do it again.
    private static void OnGridLinesChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not TreeDataGrid grid) return;

        grid.RefreshRealizedRows();
        grid.RefreshStrips();
    }

    public Int32 AlternationCount
    {
        get => GetValue<Int32>(AlternationCountProperty);
        set => SetValue(AlternationCountProperty, value);
    }

    /// <summary>Member holding a node's children, e.g. <c>Children</c>. Empty means a flat table.</summary>
    public static readonly AdamantiumProperty ChildrenPathProperty = AdamantiumProperty.Register(nameof(ChildrenPath),
        typeof(String), typeof(TreeDataGrid), new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure,
            OnChildrenPathChanged));

    public String ChildrenPath
    {
        get => GetValue<String>(ChildrenPathProperty);
        set => SetValue(ChildrenPathProperty, value);
    }

    /// <summary>Member saying whether a record has children, e.g. <c>HasChildren</c>, for children read only as its
    /// branch opens - loaded then, from a debugger or a service: the expander shows without asking for them. Empty means
    /// the children are looked at.</summary>
    public static readonly AdamantiumProperty HasChildrenPathProperty = AdamantiumProperty.Register(
        nameof(HasChildrenPath), typeof(String), typeof(TreeDataGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, OnChildrenPathChanged));

    public String HasChildrenPath
    {
        get => GetValue<String>(HasChildrenPathProperty);
        set => SetValue(HasChildrenPathProperty, value);
    }

    /// <summary>Member holding whether a record's branch is open, e.g. <c>IsExpanded</c>: read as the rows are built, so
    /// a branch open in the record comes back open; written as it opens or closes - when a record may load its children;
    /// and followed on a record that tells its changes, so one the application opens or shuts opens or shuts its row.
    /// </summary>
    public static readonly AdamantiumProperty IsExpandedPathProperty = AdamantiumProperty.Register(
        nameof(IsExpandedPath), typeof(String), typeof(TreeDataGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, OnChildrenPathChanged));

    public String IsExpandedPath
    {
        get => GetValue<String>(IsExpandedPathProperty);
        set => SetValue(IsExpandedPathProperty, value);
    }

    /// <summary>The member a record is known BY, when the tree is a flat list joined on keys rather than records
    /// holding their own children. Set with <see cref="ParentKeyPath"/>; either alone says nothing.
    /// <para>This is the shape data arrives in from a database or a service - rows with an id and a parent id - and it
    /// was the one kind of tree this table could only be told about in code.</para></summary>
    public static readonly AdamantiumProperty KeyPathProperty = AdamantiumProperty.Register(nameof(KeyPath),
        typeof(String), typeof(TreeDataGrid), new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure,
            OnRelationChanged));

    public String KeyPath
    {
        get => GetValue<String>(KeyPathProperty);
        set => SetValue(KeyPathProperty, value);
    }

    /// <summary>The member holding the key of the record this one belongs to. A record naming none, naming one no
    /// record in the list answers to, or naming itself, stands at the top.</summary>
    public static readonly AdamantiumProperty ParentKeyPathProperty = AdamantiumProperty.Register(
        nameof(ParentKeyPath), typeof(String), typeof(TreeDataGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, OnRelationChanged));

    public String ParentKeyPath
    {
        get => GetValue<String>(ParentKeyPathProperty);
        set => SetValue(ParentKeyPathProperty, value);
    }

    private static void OnRelationChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e) =>
        (d as TreeDataGrid)?.Refresh();

    // Both, or neither: one path alone cannot say what belongs to what, and half a relation quietly doing nothing is
    // the kind of no-op nobody finds.
    private bool HasKeyRelation =>
        KeyPath is { Length: > 0 } && ParentKeyPath is { Length: > 0 } && ChildrenSelector == null;

    private DataGridKeyRelation _relation;

    /// <summary>Height of one row, or <c>NaN</c> to take the height of what is in them. A number makes the vertical
    /// window arithmetic rather than a measurement, which is what a big table needs; the theme sets one.</summary>
    public static readonly AdamantiumProperty RowHeightProperty = AdamantiumProperty.Register(nameof(RowHeight),
        typeof(Double), typeof(TreeDataGrid), new PropertyMetadata(Double.NaN, PropertyMetadataOptions.AffectsMeasure,
            OnRowHeightChanged));

    // A row takes the height as it is bound: those in sight are bound again, and their host counts by the new one.
    private static void OnRowHeightChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not TreeDataGrid grid) return;

        grid.RefreshRowExceptionHeights();
        grid.RefreshRealizedRows();
        (grid.ItemsHostPanel as IMeasurableComponent)?.InvalidateMeasure();
    }

    public Double RowHeight
    {
        get => GetValue<Double>(RowHeightProperty);
        set => SetValue(RowHeightProperty, value);
    }

    /// <summary>Pixels of indent per level of depth, applied by the column that shows the expander and by no other.</summary>
    public static readonly AdamantiumProperty IndentProperty = AdamantiumProperty.Register(nameof(Indent),
        typeof(Double), typeof(TreeDataGrid), new PropertyMetadata(16.0, PropertyMetadataOptions.AffectsMeasure));

    public Double Indent
    {
        get => GetValue<Double>(IndentProperty);
        set => SetValue(IndentProperty, value);
    }

    /// <summary>Width of the expander strip inside the column that carries it.</summary>
    public static readonly AdamantiumProperty ExpanderSizeProperty = AdamantiumProperty.Register(nameof(ExpanderSize),
        typeof(Double), typeof(TreeDataGrid), new PropertyMetadata(16.0, PropertyMetadataOptions.AffectsMeasure));

    public Double ExpanderSize
    {
        get => GetValue<Double>(ExpanderSizeProperty);
        set => SetValue(ExpanderSizeProperty, value);
    }

    private static void OnChildrenPathChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e) =>
        (d as TreeDataGrid)?.RebuildFlattener();

    /// <summary>Which column carries the expander and the indent - any of them will do. One property on the CONTROL
    /// rather than a flag per column: "exactly one of these" as a boolean admits two columns claiming it. An index
    /// outside the columns is clamped.</summary>
    public static readonly AdamantiumProperty ExpanderColumnIndexProperty = AdamantiumProperty.Register(
        nameof(ExpanderColumnIndex), typeof(Int32), typeof(TreeDataGrid),
        new PropertyMetadata(0, PropertyMetadataOptions.AffectsMeasure, OnExpanderColumnChanged));

    public Int32 ExpanderColumnIndex
    {
        get => GetValue<Int32>(ExpanderColumnIndexProperty);
        set => SetValue(ExpanderColumnIndexProperty, value);
    }

    private static void OnExpanderColumnChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e) =>
        (d as TreeDataGrid)?.InvalidateColumns();

    // Whether rows nest - children by a path or a selector, a key relation, groups. Only then does the expander column
    // keep a strip for the expander and the depth: a flat list's first column draws at its own edge, as the others do.
    internal bool Nests => ChildrenSelector != null || HasKeyRelation || ChildrenPath is { Length: > 0 } ||
                           HasChildrenPath is { Length: > 0 } || GroupDescriptions.Count > 0;

    /// <summary>The column <see cref="ExpanderColumnIndex"/> names, clamped to what exists. If that column is not shown
    /// - the table is grouped by it - the expander moves to the first column that IS, or the tree could not be opened
    /// at all.</summary>
    public DataGridColumn ExpanderColumn
    {
        get
        {
            if (Columns.Count == 0) return null;

            var named = Columns[Math.Clamp(ExpanderColumnIndex, 0, Columns.Count - 1)];
            if (named.IsShown) return named;

            foreach (var column in Columns)
            {
                if (column.IsShown) return column;
            }

            return null;
        }
    }

    /// <summary>Opens or closes the row showing <paramref name="item"/> - one range edit for the whole child run.
    /// Addressed by ITEM, not by container: under virtualization the row being opened often has none.</summary>
    public void Toggle(object item) => ToggleRow(RowOf(item));

    public void Expand(object item) => ExpandRow(RowOf(item));

    public void Collapse(object item) => CollapseRow(RowOf(item));

    /// <summary>Whether the row showing <paramref name="item"/> is open.</summary>
    public bool IsExpanded(object item) => RowOf(item) is { IsExpanded: true };

    internal TreeRow RowOf(object item)
    {
        if (item is TreeRow direct) return direct;
        var rows = Rows;
        if (rows == null || item == null) return null;

        // A scan, and deliberately: this answers a click, not a layout pass, and a dictionary would have to stay in
        // step with every splice for no gain at the rate a person can toggle rows.
        for (var i = 0; i < rows.Count; i++)
        {
            if (Equals(rows[i].Node, item)) return rows[i];
        }

        return null;
    }

    internal void ToggleRow(TreeRow row)
    {
        if (row is not { HasChildren: true }) return;
        if (row.IsExpanded) CollapseRow(row);
        else ExpandRow(row);
    }

    internal void ExpandRow(TreeRow row)
    {
        if (row is not { HasChildren: true } || row.IsExpanded) return;
        // A record is told BEFORE its children are read: one loading them as it opens has them there, a sorted table's
        // copy of them too.
        if (row.Node is not DataGridGroup) WriteExpanded(row.Node, true);
        _flattener.Expand(row);
        RememberOpen(row);
        RefreshRealizedRows();
    }

    internal void CollapseRow(TreeRow row)
    {
        if (row is not { IsExpanded: true }) return;
        _flattener.Collapse(row);
        RememberOpen(row);
        RefreshRealizedRows();
    }

    // Any change of the flat list - a branch opened or shut, a record added or removed in the source - MOVES the rows
    // below it, and the details panels' exceptions are indexes into that list, so they are found again here. So are the
    // selection, the active cell and the anchor: they go with their rows, and with rows taken away they go too.
    private void OnFlatRowsChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        RebuildRowExceptions();
        _recordRows = null;
        // Places forgotten: the application's records wait to be found again in the rows as they are now.
        if (e.Action is NotifyCollectionChangedAction.Reset or NotifyCollectionChangedAction.Move) AwaitListedRecords();
        var moved = e.Action switch
        {
            NotifyCollectionChangedAction.Add when e.NewItems != null => FollowRowsIn(e.NewStartingIndex, e.NewItems.Count) |
                                                                         SelectAwaitedIn(e.NewStartingIndex, e.NewItems.Count),
            NotifyCollectionChangedAction.Remove when e.OldItems != null => FollowRowsOut(e.OldStartingIndex, e.OldItems.Count),
            NotifyCollectionChangedAction.Reset or NotifyCollectionChangedAction.Move => ForgetPlaces() |
                                                                                         SelectAwaitedIn(0, Rows?.Count ?? 0),
            _ => false
        };

        if (moved) RefreshFollowingRows();
    }

    // A record read again - it has children now, or none: its row shows the expander, or not.
    private void OnRowReread(TreeRow row) => RefreshRealizedRows();

    // A record's own member, IsExpandedPath's, set by the application - not written by the grid: its row opens or shuts.
    // The record said it already, so nothing is written back; its children are read as they are now - it may have
    // gained some since its row was built.
    private void OnExpansionAsked(TreeRow row)
    {
        if (_writingRecord) return;
        if (row.IsExpanded) _flattener.Collapse(row);
        else _flattener.Expand(row);
        RefreshRealizedRows();
    }

    // The grid telling a record it opened or shut: heard back as its member changes, it is no ask of the application's.
    private void WriteExpanded(object record, bool isExpanded)
    {
        _writingRecord = true;
        try
        {
            _setExpanded(record, isExpanded);
        }
        finally
        {
            _writingRecord = false;
        }
    }

    // Whether anything selected, active or edited moved.
    private bool FollowRowsIn(int index, int count)
    {
        if (index < 0 || count <= 0) return false;

        var moved = SelectedCells.InsertRows(index, count);
        if (ActiveRow >= index) { ActiveRow += count; moved = true; }
        if (_anchorRow >= index) _anchorRow += count;
        if (EditingRow >= index) { EditingRow += count; moved = true; }
        return moved;
    }

    private bool FollowRowsOut(int index, int count)
    {
        if (index < 0 || count <= 0) return false;

        var moved = SelectedCells.RemoveRows(index, count);
        var active = RowAfterRemoving(ActiveRow, index, count);
        moved |= active != ActiveRow;
        ActiveRow = active;
        _anchorRow = RowAfterRemoving(_anchorRow, index, count);
        // The record edited went with its rows: its edit goes too, never written into the row now in its place.
        if (EditingRow >= index)
        {
            var editing = RowAfterRemoving(EditingRow, index, count);
            if (editing < 0) CancelEdit();
            else EditingRow = editing;
            moved = true;
        }

        return moved;
    }

    // Places no longer say which rows: nothing is left on the wrong ones.
    private bool ForgetPlaces()
    {
        CancelEdit();
        SelectedCells.Clear();
        ActiveRow = -1;
        _anchorRow = -1;
        return true;
    }

    // A row's place once count rows from index went: gone with them is -1.
    private static int RowAfterRemoving(int row, int index, int count) =>
        row < index ? row : row < index + count ? -1 : row - count;

    // A selected cell run, the active cell and the anchor, by their records, across rows made again.
    private readonly record struct HeldCells(object Node, int FirstColumn, int LastColumn);

    private sealed record HeldSelection(List<HeldCells> Cells, object Active, int ActiveColumn, object Anchor, object Edited);

    private HeldSelection HoldSelection()
    {
        var rows = Rows;
        if (rows == null || rows.Count == 0) return null;

        List<HeldCells> cells = [];
        foreach (var range in SelectedCells.Ranges)
        {
            for (var row = range.FirstRow; row <= range.LastRow && row < rows.Count; row++)
                cells.Add(new HeldCells(rows[row].Node, range.FirstColumn, range.LastColumn));
        }

        return new HeldSelection(cells, NodeAt(rows, ActiveRow), ActiveColumn, NodeAt(rows, _anchorRow),
            IsEditing ? NodeAt(rows, EditingRow) : null);
    }

    private static object NodeAt(FlatRowCollection rows, int row) => row >= 0 && row < rows.Count ? rows[row].Node : null;

    private void PutSelectionBack(HeldSelection held)
    {
        var rows = Rows;
        if (held == null || rows == null)
        {
            ForgetPlaces();
            return;
        }

        // Each record's first row: a record shown twice is selected where it stands first.
        var places = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        for (var row = 0; row < rows.Count; row++)
        {
            if (rows[row].Node is { } node) places.TryAdd(node, row);
        }

        List<CellRange> ranges = [];
        foreach (var cell in held.Cells.Where(cell => cell.Node != null && places.ContainsKey(cell.Node))
                     .OrderBy(cell => cell.FirstColumn).ThenBy(cell => cell.LastColumn).ThenBy(cell => places[cell.Node]))
        {
            var row = places[cell.Node];
            // Rows next to each other with the same columns stay one run: a copy and a paint walk runs, not rows.
            if (ranges.Count > 0 && ranges[^1] is var last && last.LastRow == row - 1 &&
                last.FirstColumn == cell.FirstColumn && last.LastColumn == cell.LastColumn)
                ranges[^1] = new CellRange(last.FirstRow, last.FirstColumn, row, last.LastColumn);
            else
                ranges.Add(new CellRange(row, cell.FirstColumn, row, cell.LastColumn));
        }

        SelectedCells.SetRanges(ranges);
        ActiveRow = held.Active != null && places.TryGetValue(held.Active, out var active) ? active : -1;
        ActiveColumn = ActiveRow >= 0 ? held.ActiveColumn : -1;
        _anchorRow = held.Anchor != null && places.TryGetValue(held.Anchor, out var anchor) ? anchor : -1;
        // The record edited stays edited where it stands now; gone, its edit goes - never written into another.
        if (IsEditing)
        {
            if (held.Edited != null && places.TryGetValue(held.Edited, out var edited)) EditingRow = edited;
            else CancelEdit();
        }

        RefreshCellSelectionVisuals();
    }

    // Rows keep their own copy of depth, band and expander state, so a splice above them changes what they should show.
    internal void RefreshRealizedRows()
    {
        var rows = Rows;
        foreach (var index in ItemContainerGenerator.RealizedIndices)
        {
            if (ItemContainerGenerator.ContainerFromIndex(index) is not DataGridRow row) continue;
            if (rows != null && index >= 0 && index < rows.Count) PrepareContainer(row, rows[index]);
        }

        InvalidateRealizedRows();
    }

    private void InvalidateRealizedRows()
    {
        foreach (var index in ItemContainerGenerator.RealizedIndices)
        {
            (ItemContainerGenerator.ContainerFromIndex(index) as IMeasurableComponent)?.InvalidateMeasure();
        }
    }

    private TreeFlattener _flattener;
    private IEnumerable _roots;

    /// <summary>The flattened rows this grid actually realizes. Public for tests and for anything that needs to address a
    /// row by index - which, under virtualization, is the only way to address one that has no container.</summary>
    internal FlatRowCollection Rows => _flattener?.Rows;

    protected override void ApplyItemsSource(IEnumerable newValue)
    {
        _roots = newValue;
        _sourceChanges ??= new CrossThreadChanges<NotifyCollectionChangedEventArgs>(ApplySourceChange)
        {
            DispatcherOf = () => Dispatcher
        };
        _sourceChanges.Clear();
        _sourceChanges.TakeThisThread();
        Follow(nameof(_roots), _roots as INotifyCollectionChanged, OnSourceChanged);

        RebuildFlattener();
    }

    private CrossThreadChanges<NotifyCollectionChangedEventArgs> _sourceChanges;

    // Rows of the table's own making - a relation, a filter, a sort, groups - rather than its source's own list.
    private bool MakesItsOwnRows => HasKeyRelation || Filter != null || HasColumnFilters || SortDescriptions.Count > 0
                                    || GroupDescriptions.Count > 0;

    private void OnSourceChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (!_sourceChanges.Defer(e)) ApplySourceChange(e);
    }

    // A SHAPED view is a list of this control's own making, so the flattener's splices land on it and never on the
    // application's collection - a row removed while the table is sorted or filtered would stay on screen. Re-shaping is
    // the honest answer anyway: where a new row belongs depends on the sort.
    private void ApplySourceChange(NotifyCollectionChangedEventArgs e)
    {
        // A relation made of keys is the whole TREE, not one row's place in it: a record arriving or leaving changes
        // what belongs to what, and the lookup that says so was worked out before it happened.
        if (MakesItsOwnRows)
        {
            RebuildFlattener();
            return;
        }

        // The rows themselves come through the collection's own notification, but a TOTAL is over the whole set, and
        // the set just changed. A Move is the one action that leaves it the same set, so it is the one that pays
        // nothing.
        if (e.Action != NotifyCollectionChangedAction.Move) InvalidateTotals();
    }

    private bool _totalsDirty;

    // A total is a walk of every row - measured at 25 ms per aggregating column over ten thousand - so a source that
    // announces a hundred additions one at a time must not buy a hundred walks. Raised here, paid ONCE, in the pass
    // that shows the result.
    private void InvalidateTotals()
    {
        _totalsDirty = true;
        InvalidateMeasure();
    }

    /// <summary>Where a row's children come from, when a member path cannot say it - a lookup in a dictionary, a flat
    /// table joined on a parent id, children that are computed. Wins over <see cref="ChildrenPath"/>; set it and call
    /// <see cref="Refresh"/>.</summary>
    public Func<object, IEnumerable> ChildrenSelector { get; set; }

    /// <summary>Re-reads the tree from its source - what to call after changing <see cref="ChildrenSelector"/> or after
    /// the data changed in a way the collection did not announce.</summary>
    public void Refresh() => RebuildFlattener();

    // sameRows: the caller is only REORDERING what the table already holds. A total over a set does not care what order
    // the set is in, and working one out costs a reading of the column per row - measured at 25 ms per aggregating
    // column over ten thousand rows, paid by every sort for nothing. False by default: adding or removing a row is the
    // case that must never silently keep a stale total.
    private void RebuildFlattener(bool sameRows = false)
    {
        // The rows are made again - sorted, a details panel opened, the source changed: what is selected is held by its
        // records, found again in their new places.
        var held = HoldSelection();
        Follow(nameof(_flattener), null);

        // The relation is worked out ONCE, here, and asked afterwards: finding a record's children by scanning the list
        // would be a scan per branch opened, and on ten thousand rows that is the table stopping every time someone
        // opens one.
        // A table that makes rows of its own reads a source changed on another thread as a copy taken under the
        // source's lock, and sorts the copy after letting it go: that thread must never wait on a sort. An unshaped
        // table hands the source to the flattener, which follows it live.
        object[] copy = null;
        var count = 0;
        if (MakesItsOwnRows)
        {
            using var gate = SourceGate.Hold(_roots);
            copy = gate.Copy(_roots, out count);
        }

        try
        {
            var roots = copy == null ? _roots : new ArraySegment<object>(copy, 0, count);
            _relation = HasKeyRelation && roots != null
                ? DataGridKeyRelation.Build(roots, KeyPath, ParentKeyPath)
                : null;

            _rawChildren = ChildrenSelector
                           ?? (_relation != null ? _relation.ChildrenOf : TreeChildResolver.ForPath(ChildrenPath));
            // Groups start shut like branches, since grouping is for folding; one the user opened comes back open (by
            // path). A record comes back as its own member says, when IsExpandedPath names one.
            var isExpanded = TreeChildResolver.ForBoolPath(IsExpandedPath);
            _setExpanded = TreeChildResolver.SetterForBoolPath(IsExpandedPath);
            var hasChildren = HasChildrenPath is { Length: > 0 } hasChildrenPath
                ? TreeChildResolver.ForBoolPath(hasChildrenPath)
                : null;
            // A record whose member says anew whether it has children is read again: its expander comes or goes.
            _flattener = new TreeFlattener(ShapedChildrenOf, node => IsGroupOpen(node) || isExpanded(node),
                static _ => false, DetailsFor,
                hasChildren: hasChildren == null ? null : node => node is DataGridGroup ? null : hasChildren(node),
                hasChildrenMember: Adamantium.UI.Core.Data.PathSegments.RecordMember(HasChildrenPath),
                isExpandedMember: Adamantium.UI.Core.Data.PathSegments.RecordMember(IsExpandedPath),
                dispatcherOf: () => Dispatcher);
            _shapedRoots = Group(Shape(_relation != null ? _relation.Roots : roots));
            _flattener.SetRoots(_shapedRoots);
        }
        finally
        {
            SourceGate.Return(copy);
        }

        var flattener = _flattener;
        RebuildRowExceptions();
        Items.SetSource(_flattener.Rows);
        // AFTER the items: their containers are placed anew by the time the selection is drawn on them.
        flattener.Rows.CollectionChanged += OnFlatRowsChanged;
        flattener.RowReread += OnRowReread;
        flattener.ExpansionAsked += OnExpansionAsked;
        Follow(nameof(_flattener), () =>
        {
            flattener.Rows.CollectionChanged -= OnFlatRowsChanged;
            flattener.ExpansionAsked -= OnExpansionAsked;
            flattener.RowReread -= OnRowReread;
            flattener.Clear();
        });
        // The selection there was, and the application's records still waiting for their rows.
        _recordRows = null;
        _followingRows = true;
        try
        {
            PutSelectionBack(held);
        }
        finally
        {
            _followingRows = false;
        }

        if (SelectAwaitedIn(0, Rows?.Count ?? 0)) RefreshFollowingRows();
        if (!sameRows) RefreshTotals();

        // The columns' Auto widths described the OLD data. Measuring them again against the rows on screen now is the
        // point of the reset - see DataGridColumnLayout.RecordMeasured.
        ResetAutoWidths();
    }

    private Func<object, IEnumerable> _rawChildren = static _ => null;
    private Action<object, bool> _setExpanded = static (_, _) => { };

    /// <summary>The keys the rows are sorted by, in PRIORITY order: the first decides, the next breaks its ties. The
    /// collection IS the mechanism - a page states its sort here, the strip shows it, and both are looking at the one
    /// list rather than at two ideas of what the table is sorted by.</summary>
    public DataGridSortDescriptions SortDescriptions { get; } = new();

    /// <summary>The column the rows are sorted by FIRST, or null for the source's own order. The one-key view of
    /// <see cref="SortDescriptions"/>, there because most tables have exactly one key and most callers only ever ask
    /// about it.</summary>
    public DataGridColumn SortColumn => SortDescriptions.Count > 0 ? SortDescriptions[0].Column : null;

    /// <summary>Whether <see cref="SortColumn"/> runs the other way.</summary>
    public bool SortDescending => SortDescriptions.Count > 0 && SortDescriptions[0].Descending;

    /// <summary>Where this column stands in the sort, from 1, or 0 when it is not one of the keys. What the header
    /// shows beside its arrow - with two keys and no number, an arrow on each says nothing about which decides.
    /// </summary>
    public int SortLevelOf(DataGridColumn column)
    {
        for (var i = 0; i < SortDescriptions.Count; i++)
        {
            if (ReferenceEquals(SortDescriptions[i].Column, column)) return i + 1;
        }

        return 0;
    }

    /// <summary>Which rows to keep, or null for all of them.</summary>
    public Func<object, bool> Filter { get; private set; }

    /// <summary>Sorts by a column, or clears the sort when given null. WITHIN SIBLINGS: a global reordering of a tree
    /// puts children beside strangers. In a flat table every row is a sibling, so this is the ordinary sort.</summary>
    public void SortBy(DataGridColumn column, bool descending = false)
    {
        _resorting = true;
        try
        {
            SortDescriptions.Clear();
            if (column is { CanSort: true }) SortDescriptions.Add(new DataGridSortDescription(column, descending));
        }
        finally
        {
            _resorting = false;
        }

        ApplySorting();
    }

    /// <summary>What a press on a column's header does: sorts by it, ascending first, then the other way round.</summary>
    internal void SortByHeader(DataGridColumn column)
    {
        if (column is not { CanSort: true }) return;
        SortBy(column, ReferenceEquals(SortColumn, column) && !SortDescending);
    }

    /// <summary>Adds a key AFTER the ones already there, or turns an existing one around. The table keeps what it was
    /// sorted by and breaks its ties with this - which is the whole of what a second key is for.</summary>
    public void AddSort(DataGridColumn column, bool descending = false)
    {
        if (column is not { CanSort: true }) return;

        var at = SortLevelOf(column) - 1;
        if (at >= 0) SortDescriptions[at] = new DataGridSortDescription(column, descending);
        else SortDescriptions.Add(new DataGridSortDescription(column, descending));
    }

    /// <summary>Takes one key out. The keys under it move up; the table stays sorted by the rest.</summary>
    public void RemoveSort(DataGridColumn column)
    {
        var at = SortLevelOf(column) - 1;
        if (at >= 0) SortDescriptions.RemoveAt(at);
    }

    /// <summary>Turns one key around without changing where it stands in the order.</summary>
    public void FlipSort(DataGridColumn column)
    {
        var at = SortLevelOf(column) - 1;
        if (at < 0) return;

        SortDescriptions[at] = new DataGridSortDescription(column, !SortDescriptions[at].Descending);
    }

    /// <summary>Moves a key to another place in the order - the FIRST one decides, so this is what changes which
    /// column the table is really sorted by.</summary>
    public void MoveSorting(int from, int to)
    {
        if (from < 0 || from >= SortDescriptions.Count || to < 0 || to >= SortDescriptions.Count || from == to) return;

        var key = SortDescriptions[from];

        _resorting = true;
        try
        {
            SortDescriptions.RemoveAt(from);
            SortDescriptions.Insert(to, key);
        }
        finally
        {
            _resorting = false;
        }

        ApplySorting();
    }

    /// <summary>Back to the source's own order.</summary>
    public void ClearSorting()
    {
        if (SortDescriptions.Count == 0) return;
        SortDescriptions.Clear();
    }

    // A rewrite made of several steps announces each of them, and re-sorting ten thousand rows per step is the same
    // answer bought three times over. The steps that come in pairs say so and sort once at the end.
    private bool _resorting;

    private void OnSortDescriptionsChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (!_resorting) ApplySorting();
    }

    private void ApplySorting()
    {
        ResetAutoWidths();
        RebuildFlattener(sameRows: true);

        // The header strip reads the sort state in its MEASURE (that is where it syncs), so a sort that leaves the
        // widths alone never reaches it: the arrow appeared only when something else happened to re-measure the strip.
        RefreshStrips();
        _sortPanel?.Sync();
    }

    // EVERY strip that follows the columns sideways, not just the header band. Both it and the strip of totals sit
    // OUTSIDE the rows' scroller and carry the offset themselves, so both have to be told when that offset moves -
    // told only the headers, the totals stayed at the offset they were last measured at and stood under the wrong
    // columns the moment the table was scrolled.
    private void RefreshStrips()
    {
        (_headers as IMeasurableComponent)?.InvalidateMeasure();
        (_footer as IMeasurableComponent)?.InvalidateMeasure();
        (_emptyRow as IMeasurableComponent)?.InvalidateMeasure();
    }

    /// <summary>Keeps only rows the predicate accepts - AND their ancestors, because a match nobody can reach is not a
    /// match. An ancestor shown this way is a signpost, not a result.</summary>
    public void SetFilter(Func<object, bool> filter)
    {
        Filter = filter;
        ResetAutoWidths();
        RebuildFlattener();
    }

    /// <summary>This column's filter, made on demand. Editing it changes nothing until <see cref="ApplyFilters"/> is
    /// called - a filter is set up and then applied, never one keystroke at a time.</summary>
    public DataGridColumnFilter FilterFor(DataGridColumn column)
    {
        if (column == null) return null;
        _columnFilters ??= new Dictionary<DataGridColumn, DataGridColumnFilter>();
        if (!_columnFilters.TryGetValue(column, out var filter)) _columnFilters[column] = filter = new DataGridColumnFilter();
        return filter;
    }

    /// <summary>Whether this column is narrowing the table right now - what the header's funnel is lit by.</summary>
    public bool IsFiltered(DataGridColumn column) =>
        column != null && _columnFilters != null && _columnFilters.TryGetValue(column, out var filter) && filter.IsActive;

    /// <summary>Re-runs the rows through the column filters. Called when a filter is applied or cleared.</summary>
    public void ApplyFilters()
    {
        ResetAutoWidths();
        RebuildFlattener();
        RefreshStrips();
    }

    /// <summary>Drops one column's filter and re-runs the rest.</summary>
    public void ClearColumnFilter(DataGridColumn column)
    {
        if (column == null || _columnFilters == null || !_columnFilters.Remove(column)) return;
        ApplyFilters();
    }

    /// <summary>Drops every column filter at once. What the funnels set is only undoable through the funnels, so
    /// whatever takes them away has to undo it.</summary>
    public void ClearColumnFilters()
    {
        if (_columnFilters is not { Count: > 0 }) return;

        _columnFilters.Clear();
        ApplyFilters();
    }

    /// <summary>Every value this column holds, in the order first seen, taken from the WHOLE source and not from the
    /// rows on screen - a value list that showed only what is visible would be a list of what you already have.
    /// <para>Rows hidden by OTHER columns' filters are still counted: the point of the list is to get them back.</para></summary>
    public IReadOnlyList<object> DistinctValues(DataGridColumn column)
    {
        var values = new List<object>();
        if (column == null) return values;

        var seen = new HashSet<string>();
        Collect(ItemsSource, column, values, seen);
        return values;
    }

    private void Collect(IEnumerable source, DataGridColumn column, List<object> values, HashSet<string> seen)
    {
        if (source == null) return;

        foreach (var item in source)
        {
            var value = ValueOf(column, item);
            if (seen.Add(column.TextOf(value))) values.Add(value);
            Collect(_rawChildren(item), column, values, seen);
        }
    }

    /// <summary>What a column stands for on one row - the one value sorting, filtering and copying all read. The
    /// column's own binding answers, so it is what the cell shows; a template column states a
    /// <see cref="DataGridColumn.SortMemberPath"/> instead.</summary>
    private object ValueOf(DataGridColumn column, object node) =>
        column.Binding != null ? column.Read(column.Binding, node) : column.ReadPath(node);

    private Dictionary<DataGridColumn, DataGridColumnFilter> _columnFilters;

    internal void RenameDayWord(DataGridColumn column, string was, string now)
    {
        if (was == now) return;
        if (_columnFilters == null || !_columnFilters.TryGetValue(column, out var filter)
            || column is DataGridDurationColumn { Parts: var parts } && (parts & DurationParts.Days) == 0)
        {
            RefreshRealizedRows();
            return;
        }

        string Again(string text)
        {
            if (!string.IsNullOrEmpty(was))
            {
                var at = text.IndexOf(" " + was + " ", StringComparison.Ordinal);
                if (at >= 0)
                {
                    var word = string.IsNullOrEmpty(now) ? " " : " " + now + " ";
                    return text[..at] + word + text[(at + was.Length + 2)..];
                }

                if (!text.EndsWith(" " + was, StringComparison.Ordinal)) return text;

                var rest = text[..^(was.Length + 1)];
                return string.IsNullOrEmpty(now) ? rest : rest + " " + now;
            }

            return string.IsNullOrEmpty(now) ? text
                : System.Text.RegularExpressions.Regex.Replace(text, "^([-−]?[0-9]+)( |$)",
                    m => m.Groups[1].Value + " " + now + m.Groups[2].Value);
        }

        if (filter.Included != null)
        {
            var ticked = new HashSet<string>();
            foreach (var text in filter.Included) ticked.Add(Again(text));
            filter.Included = ticked;
        }

        foreach (var condition in new[] { filter.First, filter.Second })
        {
            if (condition.Value is string text && condition.Operator is DataGridFilterOperator.IsEqualTo
                    or DataGridFilterOperator.IsNotEqualTo or DataGridFilterOperator.IsGreaterThan
                    or DataGridFilterOperator.IsLessThan)
                condition.Value = Again(text);
        }
        ForgetReads(column);
        if (filter.IsActive) ApplyFilters();
        RefreshRealizedRows();
    }

    internal void Rekey(DataGridColumn column, Func<object, string> was, Func<string, object> wasRead, bool narrower)
    {
        if (_columnFilters == null || !_columnFilters.TryGetValue(column, out var filter))
        {
            RefreshRealizedRows();
            return;
        }

        if (filter.Included != null)
        {
            var ticked = new HashSet<string>();
            var all = new HashSet<string>();
            Rekey(ItemsSource, column, was, filter.Included, ticked, all);
            filter.Included = ticked.SetEquals(all) && all.Count > 0 ? null : ticked;
        }

        foreach (var condition in new[] { filter.First, filter.Second })
        {
            if (narrower && condition.Value is string text && condition.Operator is DataGridFilterOperator.IsEqualTo
                    or DataGridFilterOperator.IsNotEqualTo or DataGridFilterOperator.IsGreaterThan
                    or DataGridFilterOperator.IsLessThan
                && wasRead(text) is { } value and not string && was(value) == text)
                condition.Value = column.TextOf(value);
        }

        ForgetReads(column);
        if (filter.IsActive) ApplyFilters();
        RefreshRealizedRows();
    }

    private void Rekey(IEnumerable source, DataGridColumn column, Func<object, string> was, HashSet<string> included,
        HashSet<string> into, HashSet<string> all)
    {
        if (source == null) return;

        foreach (var item in source)
        {
            var value = ValueOf(column, item);
            var text = column.TextOf(value);
            all.Add(text);
            if (included.Contains(was(value))) into.Add(text);
            Rekey(_rawChildren(item), column, was, included, into, all);
        }
    }

    internal void ForgetReads(DataGridColumn column)
    {
        if (_columnFilters == null || !_columnFilters.TryGetValue(column, out var filter)) return;

        filter.First.Forget();
        filter.Second.Forget();
    }

    protected override void OnLanguageChanged(string previous)
    {
        var was = Adamantium.Localization.Languages.CultureOf(previous);
        var now = Adamantium.Localization.Languages.Culture;
        if (Equals(was, now)) return;

        if (_columnFilters != null)
        {
            var sample = ItemsSource?.Cast<object>().FirstOrDefault();
            foreach (var (column, filter) in _columnFilters)
            {
                column.Meet(sample);
                string Again(string text) =>
                    column.ValueOfText(text, null, was) is { } value and not string && column.TextOf(value, was) == text
                        ? column.TextOf(value, now)
                        : text;

                if (filter.Included != null)
                {
                    var ticked = new HashSet<string>();
                    foreach (var text in filter.Included) ticked.Add(Again(text));
                    filter.Included = ticked;
                }

                foreach (var condition in new[] { filter.First, filter.Second })
                {
                    condition.Forget();
                    if (condition.Value is string text && condition.Operator is DataGridFilterOperator.IsEqualTo
                            or DataGridFilterOperator.IsNotEqualTo or DataGridFilterOperator.IsGreaterThan
                            or DataGridFilterOperator.IsLessThan)
                        condition.Value = Again(text);
                }
            }

            if (HasColumnFilters) ApplyFilters();
        }

        RefreshRealizedRows();
    }

    private bool HasColumnFilters
    {
        get
        {
            if (_columnFilters == null) return false;
            foreach (var pair in _columnFilters)
            {
                if (pair.Value.IsActive) return true;
            }

            return false;
        }
    }

    /// <summary>The columns the rows are grouped by, outermost first; empty means no grouping. Filled by dropping a
    /// header into the grouping strip, or through <see cref="GroupBy"/>.</summary>
    public DataGridGroupDescriptions GroupDescriptions { get; } = new();

    /// <summary>Groups the rows by a column, or removes it from the grouping when it is already there - what dropping a
    /// header into the grouping panel does. An open edit is committed first, and a commit that is refused leaves the
    /// grouping as it is.</summary>
    public void GroupBy(DataGridColumn column)
    {
        if (column == null || !CommitCellEdit())
        {
            return;
        }

        if (!GroupDescriptions.Remove(column)) GroupDescriptions.Add(column);
    }

    /// <summary>Moves a column to another place in the grouping - what carrying its chip along the strip does. The
    /// order of <see cref="GroupDescriptions"/> IS the nesting, so this is how deep a column groups.</summary>
    public void MoveGrouping(int from, int to)
    {
        if (from < 0 || from >= GroupDescriptions.Count || to < 0 || to >= GroupDescriptions.Count || from == to) return;

        var column = GroupDescriptions[from];

        // Two writes, ONE regrouping: the table in between is grouped by a column that is on its way somewhere, and
        // rebuilding it there would throw away work to show a state nobody asked for.
        _regrouping = true;
        GroupDescriptions.RemoveAt(from);
        GroupDescriptions.Insert(to, column);
        _regrouping = false;

        ApplyGrouping();
    }

    /// <summary>Whether the table keeps an empty row at the bottom. Empty always - a placeholder under the records; where
    /// <see cref="CanUserAddRows"/> is on as well, a new record is typed into it, and it is the only way to fill a table
    /// that is empty. Off by default: it changes the SHAPE of the table, and a table that grew a row nobody asked for
    /// would be a surprise.</summary>
    public static readonly AdamantiumProperty ShowEmptyRowProperty = AdamantiumProperty.Register(
        nameof(ShowEmptyRow), typeof(bool), typeof(TreeDataGrid),
        new PropertyMetadata(false, OnShowEmptyRowChanged));

    public bool ShowEmptyRow
    {
        get => GetValue<bool>(ShowEmptyRowProperty);
        set => SetValue(ShowEmptyRowProperty, value);
    }

    /// <summary>What the empty row says while a record may be typed into it. A row that looks like a gap at the end of
    /// the table is a row nobody presses. The theme says it in the application's language. A placeholder row - adding
    /// off - says nothing.</summary>
    public static readonly AdamantiumProperty EmptyRowHintProperty = AdamantiumProperty.Register(
        nameof(EmptyRowHint), typeof(string), typeof(TreeDataGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender, OnEmptyRowHintChanged));

    public string EmptyRowHint
    {
        get => GetValue<string>(EmptyRowHintProperty);
        set => SetValue(EmptyRowHintProperty, value);
    }

    private static void OnShowEmptyRowChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e) =>
        (d as TreeDataGrid)?.RebuildFlattener();

    private static void OnEmptyRowHintChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not TreeDataGrid grid) return;
        grid.RefreshRealizedRows();
        (grid._emptyRow as IMeasurableComponent)?.InvalidateMeasure();
    }

    /// <summary>Blank space after the last row so it scrolls clear of a horizontal scrollbar laid over the rows; added only
    /// when the table can scroll sideways. A theme whose bar takes a strip of its own below the rows sets it to 0.</summary>
    public static readonly AdamantiumProperty EndPaddingProperty = AdamantiumProperty.Register(
        nameof(EndPadding), typeof(Double), typeof(TreeDataGrid),
        new PropertyMetadata(16.0, PropertyMetadataOptions.AffectsMeasure));

    public Double EndPadding
    {
        get => GetValue<Double>(EndPaddingProperty);
        set => SetValue(EndPaddingProperty, value);
    }

    /// <summary>The empty row, registered by the template. Its edit is the grid's edit - one CommitEdit answers for both -
    /// because a table with two independent editors open is a table with two current cells.</summary>
    internal void AdoptEmptyRow(DataGridEmptyRowPresenter strip) => _emptyRow = strip;

    private DataGridEmptyRowPresenter _emptyRow;

    /// <summary>Ungroups everything.</summary>
    public void ClearGrouping()
    {
        if (GroupDescriptions.Count == 0) return;

        GroupDescriptions.Clear();
    }

    private bool _regrouping;

    // The collection IS the grouping, so what follows from changing it belongs to the collection and not to the three
    // methods that happen to be the polite way of doing it. Spread across those, the public collection was an invitation
    // to a silent no-op: adding a column to it grouped by nothing at all - no rebuild, no chip in the strip, the column
    // still offered in the selector - until something unrelated happened to rebuild the table.
    private void OnGroupDescriptionsChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (!_regrouping) ApplyGrouping();
    }

    private void ApplyGrouping()
    {
        // The nesting names every path, and it just changed: what was open was open in a grouping that no longer exists.
        _openGroups.Clear();
        RebuildFlattener();
        _groupPanel?.Sync();
        _columnSelector?.Sync();
    }

    // WHICH GROUPS STAND OPEN, by path rather than by object. A sort, a filter or a regrouping builds every group
    // afresh, so remembering the objects would forget the user's work every time the table was re-shaped - open a
    // group, sort a column, and it shut again.
    private readonly HashSet<string> _openGroups = new();

    private bool IsGroupOpen(object node) => node is DataGridGroup group && _openGroups.Contains(group.Path);

    // A group by its path; a record in its own member, when IsExpandedPath names one.
    private void RememberOpen(TreeRow row)
    {
        if (row?.Node is not DataGridGroup group)
        {
            if (row != null) WriteExpanded(row.Node, row.IsExpanded);
            return;
        }

        if (row.IsExpanded) _openGroups.Add(group.Path);
        else _openGroups.Remove(group.Path);
    }

    // WHICH RECORDS SHOW THEIR PANEL, by the record itself - not by row number, which moves the moment a group opens or
    // a sort runs, and not by path, which a record has none of. Reference identity is what a record IS here.
    private readonly HashSet<object> _openDetails = new();

    private object DetailsFor(object node) =>
        RowDetailsTemplate != null && _openDetails.Contains(node) ? new DataGridRowDetails(node) : null;

    /// <summary>Whether this record is showing the panel under itself.</summary>
    public bool IsRowDetailsOpen(object item) => item != null && _openDetails.Contains(item);

    /// <summary>Shows or hides the panel under a record. Does nothing without a <see cref="RowDetailsTemplate"/>: there
    /// would be nothing to put in it, and an empty band opening under a row is a table that looks broken.</summary>
    public void ToggleRowDetails(object item)
    {
        if (item == null || RowDetailsTemplate == null) return;

        // Shutting one FORGETS its height: the panel is rebuilt from the template when it opens again, and a remembered
        // number would place the new one at the old one's size for a pass.
        if (!_openDetails.Remove(item)) _openDetails.Add(item);
        else _detailsHeights.Remove(item);

        RebuildFlattener(sameRows: true);
    }

    // Where the details rows sit and how much taller than a row each one stands - the panel's uniform stack plus these
    // few exceptions. Rebuilt whenever the flat list is, because an index is only meaningful against one list.
    private readonly List<(int Index, double Extra)> _rowExceptions = new();

    internal IReadOnlyList<(int Index, double Extra)> RowExtentExceptions => _rowExceptions;

    // The exceptions ARE the panels, in ascending order, so counting the ones above a row is a short walk over the
    // handful that are open rather than over the rows.
    private int DetailsRowsBefore(int index)
    {
        var count = 0;
        for (var i = 0; i < _rowExceptions.Count && _rowExceptions[i].Index < index; i++) count++;
        return count;
    }

    // What each open panel MEASURED, by the record it belongs to. Separate from the flat list because a panel's height
    // is a property of its content, not of where the row happens to sit: a sort moves the row and the panel is the same
    // height it was.
    private readonly Dictionary<object, double> _detailsHeights = new();

    /// <summary>How tall a record's panel stands: what it measured, or <see cref="RowDetailsHeight"/> until it has.
    /// The default is the FIRST GUESS rather than the answer - a panel is placed before it is built, and the stack has
    /// to be told some number to put the rows below it at.</summary>
    public double HeightOfRowDetails(object item) =>
        item != null && _detailsHeights.TryGetValue(item, out var measured) ? measured : RowDetailsHeight;

    // A realized panel reporting what its content came to - the same shape as the number strip reporting its width, and
    // for the same reason: what a thing takes cannot be known before it is built, and the pass that placed it ran first.
    // BOTH ways, unlike the strip: a tab switched inside a panel makes it shorter as readily as taller, and a height
    // that only ever grew would leave a band of nothing under the short one.
    /// <summary>What a built panel came to. Public because it is the seam a test drives: a tab switched inside a panel
    /// is exactly this call, and reaching it through a real layout pass would test the tab control instead.</summary>
    public void ReportRowDetailsHeight(object item, double height)
    {
        if (item == null || height <= 0) return;
        if (_detailsHeights.TryGetValue(item, out var known) && Math.Abs(known - height) < 0.5) return;

        _detailsHeights[item] = height;
        RefreshRowExceptionHeights();
        _detailsHeightChanged = true;
        InvalidateMeasure();
    }

    // The report is made from INSIDE the rows panel's own measure, and a virtualizing panel mutes its invalidation for
    // the length of that pass - so telling it there is telling nobody. The flag carries the news out to the end of this
    // grid's measure, where the panel is no longer measuring and can be asked again, exactly as a re-grown Auto column
    // is handled below.
    private bool _detailsHeightChanged;

    // WHERE the panels are. A walk over every row, so it runs only when the flat list itself changed - a rebuild, a
    // branch opened or shut, a record added or removed - because that is the only thing that can move an index. Ten thousand rows walked on every
    // measure is what a panel reporting its height used to cost: eight open panels, twice a frame, and the scroll
    // stuttered.
    private void RebuildRowExceptions()
    {
        _rowExceptions.Clear();
        if (_openDetails.Count == 0 || Rows == null) return;

        for (var i = 0; i < Rows.Count; i++)
        {
            if (Rows[i].Node is DataGridRowDetails details)
                _rowExceptions.Add((i, HeightOfRowDetails(details.Item) - RowHeight));
        }
    }

    // ...and HOW TALL they are, which changes without anything moving (a tab switched inside one). The rows are where
    // they were, so this re-reads the few exceptions in place instead of looking for them again.
    private void RefreshRowExceptionHeights()
    {
        var rows = Rows;
        if (rows == null) return;

        for (var i = 0; i < _rowExceptions.Count; i++)
        {
            var at = _rowExceptions[i].Index;
            if (at >= 0 && at < rows.Count && rows[at].Node is DataGridRowDetails details)
                _rowExceptions[i] = (at, HeightOfRowDetails(details.Item) - RowHeight);
        }
    }

    /// <summary>Shuts every open panel.</summary>
    public void CollapseAllRowDetails()
    {
        if (_openDetails.Count == 0) return;

        _openDetails.Clear();
        RebuildFlattener(sameRows: true);
    }

    /// <summary>What a record's panel is built from, bound against the record itself. Null (the default) means the table
    /// has no such panel at all and no row offers to open one.</summary>
    public static readonly AdamantiumProperty RowDetailsTemplateProperty = AdamantiumProperty.Register(
        nameof(RowDetailsTemplate), typeof(DataTemplate), typeof(TreeDataGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, OnRowDetailsTemplateChanged));

    /// <summary>How tall that panel stands. One number for every panel, because the rows are virtualized against a
    /// uniform pitch and a panel that measured itself would have to be measured before it was built.</summary>
    public static readonly AdamantiumProperty RowDetailsHeightProperty = AdamantiumProperty.Register(
        nameof(RowDetailsHeight), typeof(Double), typeof(TreeDataGrid),
        new PropertyMetadata(160.0, PropertyMetadataOptions.AffectsMeasure));

    public DataTemplate RowDetailsTemplate
    {
        get => GetValue<DataTemplate>(RowDetailsTemplateProperty);
        set => SetValue(RowDetailsTemplateProperty, value);
    }

    public Double RowDetailsHeight
    {
        get => GetValue<Double>(RowDetailsHeightProperty);
        set => SetValue(RowDetailsHeightProperty, value);
    }

    // Taking the template away shuts every panel with it: the rows would otherwise stand open over nothing.
    private static void OnRowDetailsTemplateChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is TreeDataGrid { RowDetailsTemplate: null } grid) grid.CollapseAllRowDetails();
    }

    /// <summary>Opens every group down to <paramref name="depth"/> levels and shuts the rest: 0 folds the table to its
    /// outermost captions, <see cref="GroupDescriptions"/>.Count opens all of it.
    /// <para>A table grouped two or three columns deep is not something anyone opens by hand - ten thousand rows by
    /// region and batch make 495 captions.</para></summary>
    public void ExpandGroupsTo(int depth)
    {
        if (GroupDescriptions.Count == 0) return;

        _openGroups.Clear();
        foreach (var group in AllGroups())
        {
            if (group.Level < depth) _openGroups.Add(group.Path);
        }

        RebuildFlattener(sameRows: true);
    }

    /// <summary>Opens every group, however deep.</summary>
    public void ExpandAllGroups() => ExpandGroupsTo(GroupDescriptions.Count);

    /// <summary>Shuts every group, leaving the outermost captions.</summary>
    public void CollapseAllGroups() => ExpandGroupsTo(0);

    private IEnumerable _shapedRoots;

    // Groups are built ONCE, over the shaped (filtered, sorted) items, and handed to the flattener as its roots. From
    // there nothing else in the control knows about grouping: a group is a node with children, so expanding one is the
    // same splice as expanding a branch and the virtualizer realizes its header like any other row.
    private IEnumerable Group(IEnumerable source)
    {
        if (source == null || GroupDescriptions.Count == 0) return source;

        return BuildGroups(source, 0, string.Empty);
    }

    // U+001F, the ASCII unit separator - invisible in an editor, and the one character a key's TEXT cannot contain, so
    // "Iberia" inside "B-01" can never read as the same path as some other pairing of the two.
    private const string GroupPathSeparator = "";

    private List<object> BuildGroups(IEnumerable source, int level, string parentPath)
    {
        var column = GroupDescriptions[level];
        var order = new List<object>();
        var byKey = new Dictionary<string, DataGridGroup>();

        foreach (var item in source)
        {
            var key = ValueOf(column, item);
            // Keyed by what the column SHOWS of the value (its text in no language) - two rows that read the same in
            // the table belong in one group whatever their boxes say.
            var id = column.KeyOf(key);

            if (!byKey.TryGetValue(id, out var group))
            {
                group = new DataGridGroup(column, key, level, parentPath + GroupPathSeparator + id);
                byKey[id] = group;
                order.Add(group);
            }

            group.Add(item);
        }

        // Groups order by key with the columns' comparison; descending only when the table is sorted by this column.
        var descending = ReferenceEquals(SortColumn, column) && SortDescending;
        order.Sort((a, b) => descending
            ? Compare(((DataGridGroup)b).Key, ((DataGridGroup)a).Key)
            : Compare(((DataGridGroup)a).Key, ((DataGridGroup)b).Key));

        if (level + 1 < GroupDescriptions.Count)
        {
            foreach (DataGridGroup group in order)
            {
                group.Replace(BuildGroups(new List<object>(group.Items), level + 1, group.Path));
            }
        }

        return order;
    }

    private IEnumerable ShapedChildrenOf(object node)
    {
        if (node is DataGridGroup group) return group.Children;

        var children = _rawChildren(node);
        if (Filter == null && !HasColumnFilters && SortDescriptions.Count == 0) return children;

        // Shaped from a copy taken under the children's lock, as the roots are.
        object[] copy;
        int count;
        using (var gate = SourceGate.Hold(children))
        {
            copy = gate.Copy(children, out count);
        }

        try
        {
            return Shape(copy == null ? children : new ArraySegment<object>(copy, 0, count));
        }
        finally
        {
            SourceGate.Return(copy);
        }
    }

    /// <summary>Whether any column asks for a total. The footer band exists exactly when one does - a strip that is
    /// always there and always empty is a strip nobody wanted - so the theme hangs the band on this.</summary>
    public static readonly AdamantiumProperty HasTotalsProperty = AdamantiumProperty.Register(nameof(HasTotals),
        typeof(bool), typeof(TreeDataGrid),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Whether the strip that a header is dropped into to group by it is shown.</summary>
    public static readonly AdamantiumProperty ShowGroupPanelProperty = AdamantiumProperty.Register(
        nameof(ShowGroupPanel), typeof(bool), typeof(TreeDataGrid),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsMeasure, OnShowGroupPanelChanged));

    // TAKING THE STRIP AWAY UNGROUPS. The strip is where a grouping is shown and where it is undone, so hiding it over
    // a grouped table would stand the table in groups with nothing saying why and no way back. Only this TRANSITION
    // does it: a page that never shows the strip and groups from code is left alone, because nothing ever turns off.
    private static void OnShowGroupPanelChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is TreeDataGrid { ShowGroupPanel: false } grid) grid.ClearGrouping();
    }

    public bool HasTotals
    {
        get => GetValue<bool>(HasTotalsProperty);
        private set => SetValue(HasTotalsProperty, value);
    }

    public bool ShowGroupPanel
    {
        get => GetValue<bool>(ShowGroupPanelProperty);
        set => SetValue(ShowGroupPanelProperty, value);
    }

    /// <summary>Whether the strip that says what the table is sorted by is shown. It is the only explicit way to sort
    /// by more than one column - and the only place the ORDER of the keys can be seen at all.</summary>
    public static readonly AdamantiumProperty ShowSortPanelProperty = AdamantiumProperty.Register(
        nameof(ShowSortPanel), typeof(bool), typeof(TreeDataGrid),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsMeasure, OnShowSortPanelChanged));

    public bool ShowSortPanel
    {
        get => GetValue<bool>(ShowSortPanelProperty);
        set => SetValue(ShowSortPanelProperty, value);
    }

    // Taking the strip away leaves the FIRST key and drops the rest - unlike the grouping strip, which unsorts
    // altogether. Sorting by one column is something the headers can say on their own and the user can undo; being
    // sorted by three with no strip to show it is a table in an order nothing explains.
    private static void OnShowSortPanelChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not TreeDataGrid { ShowSortPanel: false } grid || grid.SortDescriptions.Count <= 1) return;

        grid._resorting = true;
        try
        {
            while (grid.SortDescriptions.Count > 1) grid.SortDescriptions.RemoveAt(grid.SortDescriptions.Count - 1);
        }
        finally
        {
            grid._resorting = false;
        }

        grid.ApplySorting();
    }

    private bool AnyColumnAggregates()
    {
        foreach (var column in Columns)
        {
            if (column.Aggregate != DataGridAggregate.None) return true;
        }

        return false;
    }

    private readonly DataGridSearch _search = new();

    /// <summary>What the search panel is looking for. Setting it does NOT search - <see cref="Search"/> does, because
    /// one pass reads every shown column of every row and that is not something to spend on each keystroke: measured
    /// at some 380 ms over ten thousand rows and thirteen columns. TWO-WAY by default: the strip's own field writes
    /// here, so a page binding it and never learning what was typed would be the binding lying about the control.</summary>
    public static readonly AdamantiumProperty SearchTextProperty = AdamantiumProperty.Register(nameof(SearchText),
        typeof(String), typeof(TreeDataGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnSearchTextChanged));

    // Emptied - a field's clear button - the search is called off and its marks go: there is nothing to walk.
    private static void OnSearchTextChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is TreeDataGrid grid && string.IsNullOrEmpty(e.NewValue as string) && !string.IsNullOrEmpty(e.OldValue as string))
            grid.Search();
    }

    /// <summary>Finds the text given as its parameter, as Enter in the search strip does: a new text is looked for, the
    /// same one goes on to its next match. What a search field outside the table binds Enter to.</summary>
    public ICommand FindCommand { get; }

    /// <summary>Goes back to the match before the current one - Shift+Enter in a search field outside the table. Given a
    /// text not searched yet, it searches it first, as <see cref="FindCommand"/> does.</summary>
    public ICommand FindPreviousCommand { get; }

    // The text the last search ran for.
    private string _searched;

    /// <summary>Looks for <paramref name="text"/>, or, already looking for it, goes on to its next match.</summary>
    public void Find(string text)
    {
        // Against what was searched, not what is typed: a field bound to SearchText has it before its Enter.
        if (!string.IsNullOrEmpty(text) && string.Equals(_searched, text))
        {
            FindNext();
            return;
        }

        var emptied = string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(SearchText);
        SetCurrentValue(SearchTextProperty, text);
        // Emptied, the change has called the search off already.
        if (!emptied) Search();
    }

    /// <summary>Goes back to the match before the current one, or, given a text not searched yet, looks for it - an
    /// empty one calling the search off, as <see cref="Find"/> does. No text at all only steps back.</summary>
    public void FindPrevious(string text)
    {
        if (text == null || string.Equals(_searched, text)) FindPrevious();
        else Find(text);
    }

    /// <summary>Whether the strip that searches the table is shown. TWO-WAY by default for the same reason: the strip
    /// closes ITSELF from its own button, and a one-way binding would leave the switch that opened it standing on.</summary>
    public static readonly AdamantiumProperty ShowSearchPanelProperty = AdamantiumProperty.Register(
        nameof(ShowSearchPanel), typeof(bool), typeof(TreeDataGrid),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.BindsTwoWayByDefault,
            OnShowSearchPanelChanged));

    public String SearchText
    {
        get => GetValue<String>(SearchTextProperty);
        set => SetValue(SearchTextProperty, value);
    }

    public bool ShowSearchPanel
    {
        get => GetValue<bool>(ShowSearchPanelProperty);
        set => SetValue(ShowSearchPanelProperty, value);
    }

    /// <summary>Whether the table offers the user a say in which columns it shows - the handle at the end of the header
    /// band, and the flyout behind it.
    /// <para>Only whether it is OFFERED. What the user then chooses is the columns' own <see cref="DataGridColumn.IsVisible"/>
    /// and outlives both the flyout and this switch: turning the offer off later hides nothing and restores nothing.</para></summary>
    public static readonly AdamantiumProperty CanUserChooseColumnsProperty = AdamantiumProperty.Register(
        nameof(CanUserChooseColumns), typeof(bool), typeof(TreeDataGrid),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsMeasure));

    public bool CanUserChooseColumns
    {
        get => GetValue<bool>(CanUserChooseColumnsProperty);
        set => SetValue(CanUserChooseColumnsProperty, value);
    }

    /// <summary>Whether the user drags rows: a row pressed and moved carries its record - or, pressed among the selected
    /// rows, the records of them all, <see cref="SelectedItems"/> - as an <see cref="IReadOnlyList{T}"/> of records. A
    /// press on a row already selected changes the selection only on its release, and a press no longer sweeps a
    /// selection; Shift still extends it. Where the rows go is the application's: a table that takes the drop
    /// (<c>DragDrop.AllowDrop</c>) marks the place between its rows and names the row and the side in its drop command.
    /// </summary>
    public static readonly AdamantiumProperty CanUserDragRowsProperty = AdamantiumProperty.Register(
        nameof(CanUserDragRows), typeof(bool), typeof(TreeDataGrid), new PropertyMetadata(false, OnCanUserDragRowsChanged));

    public bool CanUserDragRows
    {
        get => GetValue<bool>(CanUserDragRowsProperty);
        set => SetValue(CanUserDragRowsProperty, value);
    }

    private static readonly PointerPressedEventHandler RowPressHandler = (sender, e) => DragDrop.PressRow((IInputComponent)sender, e);

    // The drag hears the presses its rows took - handled ones too: the row has picked its cells by then, and a press it
    // gave to a column's line or a cell's editor holds the pointer or the editor.
    private static void OnCanUserDragRowsChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not IInputComponent grid)
        {
            return;
        }

        grid.RemoveHandler(PointerEvents.PointerPressedEvent, RowPressHandler);
        if (e.NewValue is true)
        {
            grid.AddHandler(PointerEvents.PointerPressedEvent, RowPressHandler, handledEventsToo: true);
        }

        DragDrop.PressChanged(grid);
    }

    /// <summary>Whether the headers offer filter funnels at all; it can only take a funnel away, never override a column's
    /// own <see cref="DataGridColumn.CanUserFilter"/>.</summary>
    public static readonly AdamantiumProperty CanUserFilterColumnsProperty = AdamantiumProperty.Register(
        nameof(CanUserFilterColumns), typeof(bool), typeof(TreeDataGrid),
        new PropertyMetadata(true, PropertyMetadataOptions.AffectsMeasure, OnCanUserFilterColumnsChanged));

    public bool CanUserFilterColumns
    {
        get => GetValue<bool>(CanUserFilterColumnsProperty);
        set => SetValue(CanUserFilterColumnsProperty, value);
    }

    // Taking the funnels away CLEARS what they set: a filter nobody can see is a table narrowed for a reason the user
    // has no way to find or undo - the same rule as taking the search strip or the grouping panel away.
    private static void OnCanUserFilterColumnsChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not TreeDataGrid grid) return;

        if (e.NewValue is false) grid.ClearColumnFilters();
        grid.InvalidateColumns();
    }


    // Taking the strip away calls the search off, for the same reason taking the grouping strip away ungroups: what it
    // paints over the table would otherwise stay with nothing left to explain or undo it.
    private static void OnShowSearchPanelChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is TreeDataGrid { ShowSearchPanel: false } grid) grid.ClearSearch();
    }

    /// <summary>What a cell the search found is washed with, or null to leave it to the theme. A WASH, never a plate:
    /// a cell holds a check box and a meaning, and a solid color swallows both.</summary>
    public static readonly AdamantiumProperty SearchMatchBrushProperty = AdamantiumProperty.Register(
        nameof(SearchMatchBrush), typeof(Brush), typeof(TreeDataGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender, OnSearchBrushChanged));

    /// <summary>...and what the cell the search is ON is washed with.</summary>
    public static readonly AdamantiumProperty SearchCurrentMatchBrushProperty = AdamantiumProperty.Register(
        nameof(SearchCurrentMatchBrush), typeof(Brush), typeof(TreeDataGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender, OnSearchBrushChanged));

    public Brush SearchMatchBrush
    {
        get => GetValue<Brush>(SearchMatchBrushProperty);
        set => SetValue(SearchMatchBrushProperty, value);
    }

    public Brush SearchCurrentMatchBrush
    {
        get => GetValue<Brush>(SearchCurrentMatchBrushProperty);
        set => SetValue(SearchCurrentMatchBrushProperty, value);
    }

    /// <summary>What a cell holding a value its column will not accept is washed with. Named by the page like the
    /// search washes are; unset, the theme's own color stands.</summary>
    public static readonly AdamantiumProperty ValidationErrorBrushProperty = AdamantiumProperty.Register(
        nameof(ValidationErrorBrush), typeof(Brush), typeof(TreeDataGrid),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender, OnSearchBrushChanged));

    public Brush ValidationErrorBrush
    {
        get => GetValue<Brush>(ValidationErrorBrushProperty);
        set => SetValue(ValidationErrorBrushProperty, value);
    }

    /// <summary>A rule over the whole RECORD - for what no single cell can answer: a "from" later than a "to", parts
    /// that must add up. The mark goes on the ROW, because the fault belongs to none of the cells involved.
    /// <para>The record's own <see cref="System.ComponentModel.INotifyDataErrorInfo"/> is asked FIRST, with no property
    /// name - which is how that interface says "this record", not "this field".</para></summary>
    public static readonly AdamantiumProperty RowValidationRuleProperty = AdamantiumProperty.Register(
        nameof(RowValidationRule), typeof(DataGridRowValidationRule), typeof(TreeDataGrid),
        new PropertyMetadata(null, OnRowValidationRuleChanged));

    public DataGridRowValidationRule RowValidationRule
    {
        get => GetValue<DataGridRowValidationRule>(RowValidationRuleProperty);
        set => SetValue(RowValidationRuleProperty, value);
    }

    // A rule JOINS the grid's logical tree, for the reason a column does: that is what gives it a DataContext, and with
    // it {Binding} on its own properties.
    private static void OnRowValidationRuleChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not TreeDataGrid grid) return;

        if (e.OldValue is DataGridRowValidationRule gone) grid.RemoveLogicalChild(gone);
        if (e.NewValue is DataGridRowValidationRule added) grid.AddLogicalChild(added);
        grid.RefreshRealizedRows();
    }

    /// <summary>What the table does with a value its rules refuse - see <see cref="DataGridValidationMode"/>. Marking
    /// by default: trapping someone in a cell is the harsher of the two, and a table that does it without being asked
    /// is a table that cannot be left.</summary>
    public static readonly AdamantiumProperty ValidationModeProperty = AdamantiumProperty.Register(
        nameof(ValidationMode), typeof(DataGridValidationMode), typeof(TreeDataGrid),
        new PropertyMetadata(DataGridValidationMode.Mark));

    public DataGridValidationMode ValidationMode
    {
        get => GetValue<DataGridValidationMode>(ValidationModeProperty);
        set => SetValue(ValidationModeProperty, value);
    }

    /// <summary>What is wrong with a record taken as a whole, or null when nothing is. Its own report first - a
    /// <see cref="System.ComponentModel.INotifyDataErrorInfo"/> asked with NO property name is being asked about the
    /// record - then the rule the table names.</summary>
    internal string ValidateRow(object item)
    {
        if (item == null) return null;

        if (item is System.ComponentModel.INotifyDataErrorInfo reporter)
        {
            foreach (var error in reporter.GetErrors(null) ?? System.Array.Empty<object>())
            {
                if (error?.ToString() is { Length: > 0 } text) return text;
            }
        }

        return RowValidationRule is { } rule ? rule.Validate(item) : null;
    }

    // The cells take their colors when they are attached, so the ones already built have to be told.
    private static void OnSearchBrushChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e) =>
        (d as TreeDataGrid)?.RefreshRealizedRows();

    /// <summary>How many cells hold what is being searched for.</summary>
    public int MatchCount => _search.Count;

    /// <summary>Which match is being looked at, from 1; 0 when none is.</summary>
    public int CurrentMatch => _search.Current;

    /// <summary>Runs the search over what the table HOLDS - every shown column of every row behind the current shape,
    /// open or shut - and goes to the first match. A cell inside a closed group counts, and stepping onto it opens
    /// that group: a count that only covered what happens to be unfolded would be a count of the screen, not of the
    /// table.</summary>
    public void Search()
    {
        var sought = SearchText;
        _searched = sought;
        _search.Begin(sought);

        // A RUN of its own, so a search started while another is still walking simply takes over: the old one sees a
        // number that is no longer its and stops where it stands.
        _searchRun++;
        _searchAt = 0;
        _searchItems = null;

        if (string.IsNullOrEmpty(sought))
        {
            RefreshSearchVisuals();
            return;
        }

        var items = new List<object>();
        CollectSearched(items);
        _searchItems = items;

        // OFF THE INTERFACE'S THREAD when every column it has to read can be read there - see
        // DataGridColumn.ReadsWithoutTheUI. Matches come back in batches, so the table lights up while the walk is
        // still going. When some column needs its binding, the walk stays on the loop and is spread over its turns
        // instead: the binding engine belongs to that thread and cannot be taken off it.
        if (SearchReadsWithoutTheUI()) WalkSearchAway(_searchRun, items);
        else WalkSearch(_searchRun);
    }

    private bool SearchReadsWithoutTheUI()
    {
        foreach (var column in Columns)
        {
            if (!column.IsShown || !column.IsSearchable) continue;
            if (!column.ReadsWithoutTheUI) return false;
        }

        return true;
    }

    /// <summary>Whether a search is still walking the table.</summary>
    public bool IsSearching => _searchItems != null;

    // How many rows one turn of the search reads. Small enough that a turn is a few milliseconds: the whole pass over
    // ten thousand rows takes some 380 ms, and a window that stops answering for that long reads as a hang.
    private const int SearchChunk = 256;

    private int _searchRun;
    private int _searchAt;
    private List<object> _searchItems;

    // The walk runs on a THREAD OF ITS OWN and sends what it finds back to the loop in batches, so the table lights
    // up while it is still going. What it reads are plain getters on the application's own objects - no part of the
    // interface is touched from here, which is the whole reason this is allowed.
    private void WalkSearchAway(int run, List<object> items)
    {
        var dispatcher = Dispatcher;
        if (dispatcher == null)
        {
            // Nothing to come back to - a test, a grid built by hand. Then it is simply done here and now.
            WalkSearch(run);
            return;
        }

        var sought = _search.Text;
        var columns = SearchableColumns();

        Task.Run(() =>
        {
            var batch = new List<(object Item, int Column)>();

            for (var at = 0; at < items.Count; at++)
            {
                if (run != _searchRun) return;   // a newer search took over

                var item = items[at];
                foreach (var (index, column) in columns)
                {
                    if (DataGridSearch.Matches(column.TextOf(column.ReadWithoutTheUI(item)), sought))
                    {
                        batch.Add((item, index));
                    }
                }

                if (batch.Count == 0 || (at + 1) % SearchChunk != 0) continue;

                var found = batch;
                batch = new List<(object, int)>();
                dispatcher.Post(() => TakeSearchBatch(run, found, false));
            }

            var last = batch;
            dispatcher.Post(() => TakeSearchBatch(run, last, true));
        });
    }

    private List<(int Index, DataGridColumn Column)> SearchableColumns()
    {
        var columns = new List<(int, DataGridColumn)>();
        for (var i = 0; i < Columns.Count; i++)
        {
            if (Columns[i].IsShown && Columns[i].IsSearchable) columns.Add((i, Columns[i]));
        }

        return columns;
    }

    // What the walk found, taken on the LOOP: the search state and everything painted from it belong to this thread.
    private void TakeSearchBatch(int run, List<(object Item, int Column)> found, bool last)
    {
        if (run != _searchRun) return;

        var hadNone = _search.Count == 0;
        foreach (var (item, column) in found) _search.Add(item, column);

        // The FIRST match is shown the moment it arrives, not when the walk ends.
        if (hadNone && _search.Count > 0)
        {
            _search.Step(1);
            GoToMatch();
        }

        if (last) _searchItems = null;
        RefreshSearchVisuals();
    }

    // The pass is spread over the UI LOOP, one chunk per turn, when some column has to be read through its BINDING:
    // the binding engine belongs to that thread and cannot be taken off it. With no loop to spread over - a test, a
    // grid built by hand - it is done here and now instead.
    private void WalkSearch(int run)
    {
        if (run != _searchRun) return;

        var dispatcher = Dispatcher;

        do
        {
            SearchOneChunk();
        }
        while (_searchItems != null && dispatcher == null);

        if (_searchItems != null) dispatcher.Post(() => WalkSearch(run));
    }

    private void SearchOneChunk()
    {
        var sought = _search.Text;
        var stop = Math.Min(_searchAt + SearchChunk, _searchItems.Count);
        var hadNone = _search.Count == 0;

        for (; _searchAt < stop; _searchAt++)
        {
            var item = _searchItems[_searchAt];
            for (var i = 0; i < Columns.Count; i++)
            {
                var column = Columns[i];
                if (!column.IsShown || !column.IsSearchable) continue;

                // The SAME reading the walk on its own thread does: cheap where that is the same answer, through the
                // binding where it is not. One rule, so the two passes can never find different things.
                var value = column.ReadsWithoutTheUI ? column.ReadWithoutTheUI(item) : ValueOf(column, item);
                if (DataGridSearch.Matches(column.TextOf(value), sought)) _search.Add(item, i);
            }
        }

        // The FIRST match is shown the moment it is found, not when the walk ends: a hit on the first screen should
        // not wait behind ten thousand rows that are read after it.
        if (hadNone && _search.Count > 0)
        {
            _search.Step(1);
            GoToMatch();
        }

        if (_searchAt >= _searchItems.Count) _searchItems = null;
        RefreshSearchVisuals();
    }

    /// <summary>Forgets the search and the paint that goes with it.</summary>
    public void ClearSearch()
    {
        // Forgotten, the same text is searched again, not stepped through matches that are gone.
        _searched = null;
        if (_search.Count == 0 && _search.Current == 0) return;

        _search.Clear();
        RefreshSearchVisuals();
    }

    /// <summary>Steps to the next match and shows it, wrapping round at the end.</summary>
    public void FindNext() => StepSearch(1);

    /// <summary>Steps to the previous match and shows it, wrapping round at the start.</summary>
    public void FindPrevious() => StepSearch(-1);

    private void StepSearch(int by)
    {
        if (!_search.Step(by)) return;

        GoToMatch();
        RefreshSearchVisuals();
    }

    // The rows carry the paint, the strip carries the count - both have to be told, and told in one place, or the
    // strip goes on saying "3 of 47" over a table that is no longer showing any of them.
    private void RefreshSearchVisuals()
    {
        RefreshRealizedRows();
        _searchPanel?.Sync();
    }

    // Puts the current match on screen: opens whatever groups hold it, then takes the keyboard to it - which is what
    // scrolls the rows, since the cell the keyboard is on is the cell the table keeps in view.
    private void GoToMatch()
    {
        if (_search.At is not { } at) return;

        var row = RowIndexOf(at.Item);
        if (row < 0)
        {
            RevealItem(at.Item);
            row = RowIndexOf(at.Item);
        }

        if (row < 0) return;

        SelectCell(row, at.Column);
        ScrollIntoView(row, at.Column);
    }

    /// <summary>Scrolls the least it can so a cell is fully in view. By INDEX, not by container: the row a search
    /// landed on is usually thousands of rows away and has no element at all - which is exactly when it is needed.
    /// <para>The rows stand at a uniform step, so where one is takes no walk to work out.</para></summary>
    public void ScrollIntoView(int row, int column = -1)
    {
        if (_scroll == null || row < 0) return;

        var height = RowHeight > 0 ? RowHeight : 1;
        var x = _scroll.ScrollOffset.X;
        var width = 1.0;

        // The column too, when one is named: a match in a column that is off to the right is not shown by scrolling
        // down to its row. A PINNED column needs no scrolling - it is never off screen.
        if (column >= 0 && column < Columns.Count && Columns[column] is { IsFrozen: false } wanted)
        {
            x = wanted.Offset;
            width = wanted.ActualWidth;
        }

        _scroll.BringIntoView(new Rect(x, row * height, width, height));
    }

    /// <summary>Brings one column into view SIDEWAYS only. The strip for a new record stands outside the rows'
    /// scroller, so "show me this column" there has no row to name and must not move the table up or down to answer -
    /// tabbing into the last field scrolled nothing at all and the field simply left the screen.</summary>
    internal void ScrollColumnIntoView(int column)
    {
        if (_scroll == null || column < 0 || column >= Columns.Count) return;
        if (Columns[column] is not { IsFrozen: false } wanted) return;

        _scroll.BringIntoView(new Rect(wanted.Offset, _scroll.ScrollOffset.Y, wanted.ActualWidth, 1));
    }

    private int RowIndexOf(object item)
    {
        var rows = Rows;
        if (rows == null) return -1;

        for (var i = 0; i < rows.Count; i++)
        {
            if (ReferenceEquals(rows[i].Node, item)) return i;
        }

        return -1;
    }

    // Opens the chain of groups that holds an item, outermost first. A match inside a shut group is still a match, and
    // a Find that could not reach it would be counting things it cannot show.
    private void RevealItem(object item)
    {
        if (GroupDescriptions.Count == 0) return;

        var level = _shapedRoots;
        while (level != null)
        {
            DataGridGroup holding = null;
            foreach (var node in level)
            {
                if (node is DataGridGroup group && group.Items.Contains(item))
                {
                    holding = group;
                    break;
                }
            }

            if (holding == null) break;

            _openGroups.Add(holding.Path);
            level = holding.Children;
        }

        RebuildFlattener(sameRows: true);
    }

    /// <summary>Whether this cell holds what is being searched for - what a realized cell paints itself from.</summary>
    internal bool IsSearchMatch(object item, int column) => _search.Holds(item, column);

    /// <summary>Whether this cell is the match being looked at.</summary>
    internal bool IsCurrentSearchMatch(object item, int column) => _search.IsCurrent(item, column);

    private readonly Dictionary<DataGridColumn, object> _totals = new();

    /// <summary>Re-reads every column's total. Worked out ONCE per shape - a walk of the data per frame is what a
    /// footer must never cost - and again when a column changes what it asks for.</summary>
    public void RefreshTotals()
    {
        _totals.Clear();

        foreach (var group in AllGroups()) group.ForgetTotals();

        HasTotals = AnyColumnAggregates();

        if (HasTotals)
        {
            var items = new List<object>();
            CollectItems(_shapedRoots, items);

            foreach (var column in Columns)
            {
                if (column.Aggregate == DataGridAggregate.None) continue;

                _totals[column] = DataGridAggregates.Compute(column.Aggregate, Values(column, items));
            }
        }

        _footer?.Sync();
        RefreshRealizedRows();
    }

    /// <summary>This column's total over the whole table, or null when it asks for none.</summary>
    public object TotalFor(DataGridColumn column) =>
        column != null && _totals.TryGetValue(column, out var total) ? total : null;

    /// <summary>This column's total within one group - the number its header shows.</summary>
    public object TotalFor(DataGridColumn column, DataGridGroup group)
    {
        if (column == null || group == null || column.Aggregate == DataGridAggregate.None) return null;

        return group.TotalFor(column, (c, g) => DataGridAggregates.Compute(c.Aggregate, Values(c, g.Items)));
    }

    private IEnumerable<object> Values(DataGridColumn column, IEnumerable<object> items)
    {
        foreach (var item in items) yield return ValueOf(column, item);
    }

    // The rows of the TOP level behind the current shape - groups looked through, tree children NOT. A total counts what
    // the table holds rather than what is on screen, so a collapsed group changes nothing; but a branch's children
    // belong to that branch, and counting them here would make the table's total disagree with the sum of its groups'
    // (measured: 58000 against 5 x 2000) and would double-count any hierarchy that rolls up into its parent.
    private void CollectItems(IEnumerable source, List<object> into)
    {
        if (source == null) return;

        foreach (var node in source)
        {
            if (node is DataGridGroup group)
            {
                CollectItems(group.Children, into);
                continue;
            }

            into.Add(node);
        }
    }

    // What a search looks through, in the order it is shown: the records of every group - a match in a shut one opens
    // it - and, unlike a total, the children of every branch that is open, as a reader sees them under it.
    private void CollectSearched(List<object> into)
    {
        var open = new HashSet<object>(ReferenceEqualityComparer.Instance);
        if (Rows is { } rows)
        {
            foreach (var row in rows)
            {
                if (row.IsExpanded && row.Node is not DataGridGroup and not null) open.Add(row.Node);
            }
        }

        // Depth first, as the rows stand: a node's children come right after it.
        var pending = new Stack<IEnumerator>();
        if (_shapedRoots != null) pending.Push(_shapedRoots.GetEnumerator());
        while (pending.Count > 0)
        {
            var at = pending.Peek();
            if (!at.MoveNext())
            {
                pending.Pop();
                continue;
            }

            switch (at.Current)
            {
                case DataGridGroup group:
                    pending.Push(group.Children.GetEnumerator());
                    break;
                case { } node:
                    into.Add(node);
                    if (open.Contains(node) && ShapedChildrenOf(node) is { } children) pending.Push(children.GetEnumerator());
                    break;
            }
        }
    }

    private IEnumerable<DataGridGroup> AllGroups()
    {
        if (_shapedRoots == null || GroupDescriptions.Count == 0) yield break;

        var pending = new Stack<object>();
        foreach (var node in _shapedRoots) pending.Push(node);

        while (pending.Count > 0)
        {
            if (pending.Pop() is not DataGridGroup group) continue;

            yield return group;
            foreach (var child in group.Children) pending.Push(child);
        }
    }

    private IEnumerable Shape(IEnumerable source)
    {
        if (source == null) return null;

        var filtering = Filter != null || HasColumnFilters;
        if (!filtering && SortDescriptions.Count == 0) return source;

        var items = new List<object>();
        foreach (var item in source)
        {
            if (!filtering || Keep(item)) items.Add(item);
        }

        // Sorted by the SAME value the cells show and the filters test - one reading of a column, never two.
        if (SortDescriptions.Count == 0) return items;

        // The READINGS are sorted, not the rows: a comparison sort asks 2n log n times, and reading a column is not
        // free - it re-points a live binding at the row. Measured at 3900 readings for 256 rows where 256 will do, and
        // 889 ms to sort ten thousand. THREE keys must not mean three times that: every key is read once per row, up
        // front, and what the comparison walks afterwards is the readings.
        var rows = items.ToArray();
        var keys = new object[SortDescriptions.Count][];
        for (var k = 0; k < keys.Length; k++)
        {
            var column = SortDescriptions[k].Column;
            var read = new object[rows.Length];
            for (var i = 0; i < rows.Length; i++) read[i] = ValueOf(column, rows[i]);
            keys[k] = read;
        }

        // One key is the overwhelming case, and it sorts exactly as it always did - no indirection bought for a
        // tie-break that is not there.
        if (keys.Length == 1)
        {
            Array.Sort(keys[0], rows, SortDescriptions[0].Descending ? Descending : Ascending);
            return rows;
        }

        // The ORDER is sorted, not the rows and not the readings: several key arrays cannot be carried along by
        // Array.Sort, so what moves is a list of positions into all of them.
        var order = new int[rows.Length];
        for (var i = 0; i < order.Length; i++) order[i] = i;

        var descending = new bool[keys.Length];
        for (var k = 0; k < keys.Length; k++) descending[k] = SortDescriptions[k].Descending;

        Array.Sort(order, (a, b) =>
        {
            for (var k = 0; k < keys.Length; k++)
            {
                var verdict = Ascending.Compare(keys[k][a], keys[k][b]);
                if (verdict != 0) return descending[k] ? -verdict : verdict;
            }

            // Equal on every key: the source's own order decides, so a re-sort does not shuffle what it cannot tell
            // apart.
            return a.CompareTo(b);
        });

        var sorted = new object[rows.Length];
        for (var i = 0; i < order.Length; i++) sorted[i] = rows[order[i]];
        return sorted;
    }

    private static readonly IComparer<object> Ascending = Comparer<object>.Create(Compare);
    private static readonly IComparer<object> Descending = Comparer<object>.Create(static (a, b) => Compare(b, a));

    // A node survives the filter if it matches, or if anything under it does - otherwise the match would be unreachable.
    private bool Keep(object node)
    {
        if (Matches(node)) return true;

        if (_rawChildren(node) is not { } children) return false;
        foreach (var child in children)
        {
            if (Keep(child)) return true;
        }

        return false;
    }

    // The app's own filter and every column's, as one question. A row has to satisfy all of them - that is what a second
    // filtered column MEANS, and it is why they are asked together rather than one narrowing the other's leftovers.
    private bool Matches(object node)
    {
        if (Filter != null && !Filter(node)) return false;
        if (_columnFilters == null) return true;

        foreach (var pair in _columnFilters)
        {
            if (pair.Value.IsActive && ValueOf(pair.Key, node) is var value
                && !pair.Value.Passes(pair.Key.ComparedAs(value), pair.Key.TextOf(value), pair.Key.ReadsTyped))
                return false;
        }

        return true;
    }

    private static int Compare(object a, object b)
    {
        if (ReferenceEquals(a, b)) return 0;
        if (a == null) return -1;
        if (b == null) return 1;
        return a is IComparable comparable && a.GetType() == b.GetType()
            ? comparable.CompareTo(b)
            : string.Compare(a.ToString(), b.ToString(), StringComparison.CurrentCulture);
    }

    /// <summary>Moves a column to another place in the display order - what dragging its header does. The expander
    /// follows its OWN column rather than staying on an index that now belongs to another one. An open edit is committed
    /// first, and a commit that is refused leaves the columns where they are.</summary>
    public void MoveColumn(int from, int to)
    {
        if (from < 0 || from >= Columns.Count || to < 0 || to >= Columns.Count || from == to) return;
        if (!CommitCellEdit())
        {
            return;
        }

        var carrier = ExpanderColumn;
        var column = Columns[from];

        Reorder(() =>
        {
            Columns.RemoveAt(from);
            Columns.Insert(to, column);
        });

        if (carrier != null)
        {
            var index = Columns.IndexOf(carrier);
            if (index >= 0) ExpanderColumnIndex = index;
        }

        RefreshStrips();
    }

    /// <summary>Everything the user did to the columns, as one value to save: what is shown, in what order, how wide,
    /// what is pinned, what it is sorted by. A column with no <see cref="DataGridColumn.StateKey"/> is passed over -
    /// there is nothing to find it by again.</summary>
    public DataGridColumnsState CaptureColumnState()
    {
        var state = new DataGridColumnsState
        {
            SortKey = SortColumn?.StateKey,
            SortDescending = SortDescending
        };

        foreach (var key in SortDescriptions)
        {
            if (key.Column?.StateKey is { Length: > 0 } saved)
            {
                state.Sort.Add(new DataGridSortKeyState { Key = saved, Descending = key.Descending });
            }
        }

        for (var i = 0; i < Columns.Count; i++)
        {
            var column = Columns[i];
            if (column.StateKey is not { Length: > 0 } key) continue;

            state.Columns.Add(new DataGridColumnState
            {
                Key = key,
                Order = i,
                IsVisible = column.IsVisible,
                WidthValue = column.Width.Value,
                WidthKind = column.Width.GridUnitType,
                FrozenSide = column.FrozenSide
            });
        }

        return state;
    }

    /// <summary>Puts a saved arrangement back on. The table it is applied to need not be the one it came from: a column
    /// the state does not name is LEFT AS IT IS and follows the ones it does know, and a name the table no longer has
    /// is passed over. That is what lets a saved layout survive a release that added or dropped a column, instead of
    /// being thrown away whole the first time the table changes. An open edit is committed first, and a commit that is
    /// refused leaves the columns as they are.</summary>
    public void RestoreColumnState(DataGridColumnsState state)
    {
        if (state?.Columns == null || Columns.Count == 0 || !CommitCellEdit())
        {
            return;
        }

        var byKey = new Dictionary<string, DataGridColumn>(StringComparer.Ordinal);
        foreach (var column in Columns)
            if (column.StateKey is { Length: > 0 } key) byKey[key] = column;

        // WHAT each column is, before WHERE it stands: the order pass below moves objects around, and reading a
        // property off a column that has just been moved is the kind of thing that works until the day it does not.
        var wanted = new List<DataGridColumn>();
        foreach (var saved in state.Columns.OrderBy(s => s.Order))
        {
            if (saved.Key == null || !byKey.TryGetValue(saved.Key, out var column)) continue;

            column.IsVisible = saved.IsVisible;
            column.Width = new GridLength(saved.WidthValue, saved.WidthKind);
            column.FrozenSide = saved.FrozenSide;
            wanted.Add(column);
        }

        // ...then the order. The columns the state knows take the order it remembers; the ones it does not keep the
        // order they already had, after them.
        foreach (var column in Columns)
            if (!wanted.Contains(column)) wanted.Add(column);

        var carrier = ExpanderColumn;
        Reorder(() =>
        {
            Columns.Clear();
            foreach (var column in wanted)
            {
                Columns.Add(column);
            }
        });
        if (carrier != null)
        {
            var index = Columns.IndexOf(carrier);
            if (index >= 0) ExpanderColumnIndex = index;
        }

        // The LIST first, and the one-key form only when there is no list: a file written before the table could sort
        // by several carries the old fields alone, and coming back unsorted from it would be the saving quietly
        // failing.
        if (state.Sort is { Count: > 0 })
        {
            _resorting = true;
            try
            {
                SortDescriptions.Clear();
                foreach (var key in state.Sort)
                {
                    if (key?.Key is { Length: > 0 } named && byKey.TryGetValue(named, out var by) && by.CanSort)
                    {
                        SortDescriptions.Add(new DataGridSortDescription(by, key.Descending));
                    }
                }
            }
            finally
            {
                _resorting = false;
            }

            ApplySorting();
        }
        else
        {
            SortBy(state.SortKey is { Length: > 0 } sortKey && byKey.TryGetValue(sortKey, out var sortColumn)
                ? sortColumn
                : null, state.SortDescending);
        }

        RefreshStrips();
    }

    private void Reorder(Action move)
    {
        var outermost = !_reorderingColumns;
        _reorderingColumns = true;
        try
        {
            move();
        }
        finally
        {
            if (outermost)
            {
                _reorderingColumns = false;
                _emptyRow?.OnColumnsChanged();
            }
        }
    }

    private void OnColumnsChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        // A column JOINS the grid's logical tree - that is what gives it a DataContext, and with it {Binding},
        // {Ancestor} and every resource lookup on its own properties. Without this step a column is an object floating
        // beside the tree, and a list of choices owned by a view-model is unreachable from it.
        foreach (var gone in e.OldItems?.OfType<DataGridColumn>() ?? Enumerable.Empty<DataGridColumn>())
            RemoveLogicalChild(gone);

        foreach (var added in e.NewItems?.OfType<DataGridColumn>() ?? Enumerable.Empty<DataGridColumn>())
            AddLogicalChild(added);

        // Records the application chose while there were no columns to select their rows by.
        if (SelectAwaitedIn(0, Rows?.Count ?? 0)) RefreshFollowingRows();

        if (IsEditing && (EditingColumn >= Columns.Count || !ReferenceEquals(Columns[EditingColumn], _editedColumn)))
        {
            FinishEditOfShiftedColumn();
        }

        if (!_reorderingColumns)
        {
            _emptyRow?.OnColumnsChanged();
        }

        ResetAutoWidths();

        // The rows resync inside their own measure - but a row whose measure is still VALID short-circuits and never
        // runs it, so the pass has to be asked for on each of them, not just on the grid.
        InvalidateRealizedRows();
        InvalidateMeasure();
        (ItemsHostPanel as IMeasurableComponent)?.InvalidateMeasure();
    }

    /// <summary>Fits a column to the widest cell VISIBLE NOW plus its header - what a double-click on the separator does.
    /// Only the visible ones, and it cannot be otherwise: measuring the rows it has not built would mean building them,
    /// which is the whole cost virtualizing avoids. So a second double-click after scrolling may well give another width.</summary>
    public void FitColumn(int index)
    {
        if (index < 0 || index >= Columns.Count) return;

        var column = Columns[index];
        double widest = 0;

        foreach (var realized in ItemContainerGenerator.RealizedIndices)
        {
            if (ItemContainerGenerator.ContainerFromIndex(realized) is not DataGridRow row) continue;
            if (row.CellAt(index) is not { } cell) continue;
            cell.Measure(new Size<double>(double.PositiveInfinity, Double.IsNaN(RowHeight) ? double.PositiveInfinity : RowHeight));
            widest = Math.Max(widest, cell.DesiredSize.Width);
        }

        if (widest <= 0) return;
        // At the slot the width already sits in - see DataGridColumnResize.Move.
        column.SetCurrentValue(DataGridColumn.WidthProperty,
            new GridLength(Math.Clamp(widest, column.MinWidth, column.MaxWidth)));
        column.ResetMeasuredWidth();
        InvalidateColumns();
    }

    private DataGridColumnResize _columnResize;

    /// <summary>A column's width dragged by the line on its right: from its header, or from the rows while the table shows
    /// no headers.</summary>
    internal DataGridColumnResize ColumnResize => _columnResize ??= new DataGridColumnResize(this);

    /// <summary>Where a column stands in the viewport, pinned sides included: one answer for the headers' layout and for
    /// every hit-test on the columns' lines.</summary>
    internal double ScreenXOf(DataGridColumn column) =>
        column.IsFrozenLeft ? column.Offset
        : column.IsFrozenRight ? column.Offset + RightPinShift - HorizontalOffset
        : column.Offset - HorizontalOffset;

    /// <summary>Re-runs the width pass and the rows that depend on it.</summary>
    public void InvalidateColumns()
    {
        // RE-SYNCED, not merely re-measured: a column change changes WHICH CELLS a row has, and a row builds cells
        // only in its measure.
        RefreshRealizedRows();
        InvalidateMeasure();
        (ItemsHostPanel as IMeasurableComponent)?.InvalidateMeasure();

        // EVERY strip placed by the width pass, not just the headers: each one measures its parts at the columns'
        // widths, and a measure nobody invalidates never runs. The strip of totals held the width it had, so a widened
        // column left its total trimmed to an ellipsis.
        RefreshStrips();

        // ...and the strip that OFFERS the columns: a column hidden from anywhere else - a page's binding, the code
        // behind a menu - has to tick down on it too, or the switch and the table say different things.
        _columnSelector?.Sync();
    }

    private DataGridHeadersPresenter _headers;
    private DataGridFooterPresenter _footer;
    private DataGridGroupPanel _groupPanel;
    private DataGridSearchPanel _searchPanel;
    private MeasurableUIComponent _dropIndicator;
    private ScrollViewer _scroll;

    internal void AdoptHeaders(DataGridHeadersPresenter headers) => _headers = headers;

    internal void AdoptFooter(DataGridFooterPresenter footer) => _footer = footer;

    internal void AdoptGroupPanel(DataGridGroupPanel panel) => _groupPanel = panel;

    internal void AdoptSortPanel(DataGridSortPanel panel) => _sortPanel = panel;

    private DataGridSortPanel _sortPanel;

    internal void AdoptSearchPanel(DataGridSearchPanel panel) => _searchPanel = panel;

    internal void AdoptColumnSelector(DataGridColumnSelector selector) => _columnSelector = selector;

    private DataGridColumnSelector _columnSelector;
    private Popup _selectorPopup;
    private InputUIComponent _selectorButton;

    /// <summary>Opens the flyout that says which columns are shown, and returns it - offered to whoever else wants it
    /// (a shortcut, a context menu), exactly as a column header offers its filter.</summary>
    public DataGridColumnSelector OpenColumnSelector()
    {
        if (_selectorPopup == null) return null;

        // Opening BUILDS the flyout's content - it is deferred until first use - so the strip inside can only be
        // reached afterwards. Asking the grid's own template for it finds nothing.
        _selectorPopup.IsOpen = true;
        var selector = _selectorPopup.FindContentChild("PART_ColumnSelector") as DataGridColumnSelector;
        if (selector != null) selector.Owner = this;
        return selector;
    }

    private void OnSelectorButtonPressed(object sender, PointerPressedEventArgs e)
    {
        if (!CanUserChooseColumns || e.ChangedButton != MouseButtons.Left)
        {
            return;
        }

        OpenColumnSelector();
        e.Handled = true;
    }

    /// <summary>Whether <paramref name="point"/>, given in <paramref name="from"/>'s space, is over the grouping strip -
    /// what the header band asks before it decides whether a dropped column is being MOVED or being grouped by.</summary>
    internal bool IsOverGroupPanel(IUIComponent from, Vector2<double> point)
    {
        if (_groupPanel == null || !ShowGroupPanel || from == null) return false;

        var local = from.TranslatePoint(point, _groupPanel);
        var size = _groupPanel.RenderSize;
        return local.X >= 0 && local.Y >= 0 && local.X <= size.Width && local.Y <= size.Height;
    }

    /// <summary>Marks the grouping strip as the place a carried header would land, or takes the mark off it.</summary>
    internal void MarkGroupPanelTarget(bool over)
    {
        if (_groupPanel != null) _groupPanel.IsDropTarget = over;
    }

    internal bool IsOverSortPanel(IUIComponent from, Vector2<double> point)
    {
        if (_sortPanel == null || !ShowSortPanel || from == null) return false;

        var local = from.TranslatePoint(point, _sortPanel);
        var size = _sortPanel.RenderSize;
        return local.X >= 0 && local.Y >= 0 && local.X <= size.Width && local.Y <= size.Height;
    }

    /// <summary>Which strip a carried header is over, so the band that answers the drop and the band that lights up
    /// are decided in ONE place. Asked on every move of a carry, which is why it is an index and not a search.</summary>
    internal DataGridDropStrip StripUnder(IUIComponent from, Vector2<double> point)
    {
        if (IsOverGroupPanel(from, point)) return DataGridDropStrip.Grouping;
        if (IsOverSortPanel(from, point)) return DataGridDropStrip.Sorting;
        return DataGridDropStrip.None;
    }

    /// <summary>Marks one strip as the place a carried header would land, and takes the mark off the other.</summary>
    internal void MarkDropStrip(DataGridDropStrip strip)
    {
        MarkGroupPanelTarget(strip == DataGridDropStrip.Grouping);
        if (_sortPanel != null) _sortPanel.IsDropTarget = strip == DataGridDropStrip.Sorting;
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild("PART_Headers") is DataGridHeadersPresenter headers) headers.Owner = this;
        if (GetTemplateChild("PART_Footer") is DataGridFooterPresenter footer) footer.Owner = this;
        if (GetTemplateChild("PART_EmptyRow") is DataGridEmptyRowPresenter emptyRow) emptyRow.Owner = this;
        if (GetTemplateChild("PART_SortPanel") is DataGridSortPanel sortPanel) sortPanel.Owner = this;
        if (GetTemplateChild("PART_GroupPanel") is DataGridGroupPanel groupPanel) groupPanel.Owner = this;
        if (GetTemplateChild("PART_SearchPanel") is DataGridSearchPanel searchPanel) searchPanel.Owner = this;

        _selectorPopup = GetTemplateChild("PART_SelectorPopup") as Popup;
        if (_selectorButton != null) _selectorButton.PointerPressed -= OnSelectorButtonPressed;
        _selectorButton = GetTemplateChild("PART_SelectorButton") as InputUIComponent;
        if (_selectorButton != null) _selectorButton.PointerPressed += OnSelectorButtonPressed;

        // Said HERE rather than in the template: a flyout with no target is placed against whatever slot the template
        // gave the Popup itself, which put the list in the middle of the table. The handle is what it belongs to.
        if (_selectorPopup != null) _selectorPopup.PlacementTarget = _selectorButton as UIComponent;

        _dropIndicator = GetTemplateChild("PART_DropIndicator") as MeasurableUIComponent;
        TakeExportProblem(GetTemplateChild("PART_ExportProblem") as InfoBar);

        if (_scroll != null)
        {
            _scroll.ScrollChanged -= OnScrolled;
            _scroll.SizeChanged -= OnScrollHostResized;
        }

        _scroll = GetTemplateChild("PART_ScrollHost") as ScrollViewer;
        if (_scroll != null)
        {
            _scroll.ScrollChanged += OnScrolled;
            _scroll.SizeChanged += OnScrollHostResized;
        }
    }

    public override void OnRemoveTemplate()
    {
        base.OnRemoveTemplate();
        if (_scroll != null)
        {
            _scroll.ScrollChanged -= OnScrolled;
            _scroll.SizeChanged -= OnScrollHostResized;
        }

        _scroll = null;

        if (_selectorButton != null) _selectorButton.PointerPressed -= OnSelectorButtonPressed;
        _selectorButton = null;
        _selectorPopup = null;
        _columnSelector = null;
        TakeExportProblem(null);
    }

    // The rows scroll sideways inside their scroller; the HEADER strip is outside it (it must not scroll away
    // vertically), so it is moved by hand - and the column window is taken from the same number, so what is realized is
    // what can be seen. Where the rows are SHOWN, a rubber band's stretch past an end included, or the header stands
    // still while the rows give way under it.
    private void OnScrolled(object sender, EventArgs e)
    {
        HorizontalOffset = ShownScrollX();
        EndStripsWhereTheRowsEnd();
    }

    // The scroller's metrics change while it is arranged, before its own size is: its size, once known, is the other
    // half of the strip the bar takes. A child's size rising through it is not its own.
    private void OnScrollHostResized(object sender, SizeChangedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, _scroll)) EndStripsWhereTheRowsEnd();
    }

    // A theme whose vertical bar takes a strip of its own beside the rows - Graphite's, always on - leaves them narrower
    // than the grid: the header, new-record and totals strips end where the rows do, not over the bar. Where the bar
    // lies over the rows the viewport is the scroller's whole width, and nothing moves.
    // The columns are laid out against the same width the rows are seen in, so a star column fills it and the last one
    // ends at the bar instead of under it.
    private void EndStripsWhereTheRowsEnd()
    {
        var bar = _scroll == null ? 0 : Math.Max(0, _scroll.RenderSize.Width - _scroll.ViewportSize.Width);
        if (bar.Equals(_barStrip)) return;

        _barStrip = bar;
        EndBefore(_headers, bar);
        EndBefore(_emptyRow, bar);
        EndBefore(_footer, bar);
        InvalidateMeasure();
    }

    // How much of the grid's width the vertical bar takes beside the rows: nothing where it lies over them.
    private double _barStrip;

    private static void EndBefore(MeasurableUIComponent strip, double bar)
    {
        if (strip == null || (double.IsNaN(strip.MarginRight) ? 0 : strip.MarginRight).Equals(bar)) return;

        strip.SetCurrentValue(MarginRightProperty, bar);
    }

    private double ShownScrollX() => _scroll == null ? 0 : _scroll.ScrollOffset.X + _scroll.OverscrollOffset.X;

    /// <summary>Forgets what the Auto columns had settled on, so the next pass takes their widths from the rows visible
    /// NOW. Called on a source change, a column change, a sort, a filter, and a double-click on a separator.</summary>
    public void ResetAutoWidths()
    {
        foreach (var column in Columns) column.ResetMeasuredWidth();
    }

    /// <summary>A realized cell reporting what it would have taken unbounded. Only Auto columns care, and only growth
    /// counts.</summary>
    internal void ReportAutoWidth(DataGridColumn column, double desired)
    {
        if (!DataGridColumnLayout.RecordMeasured(column, desired)) return;

        // Measuring its rows, the grid lays the widths out again in this pass; a cell measured on its own later - its
        // text bound a frame after it was built - has the next pass take the new width.
        if (_measuringRows)
        {
            _autoWidthGrew = true;
            return;
        }

        InvalidateMeasure();
    }

    // The rows and strips place their cells by the widths, and a star column taking up what an Auto one gained leaves
    // them as wide as they were: measured again - text is trimmed where it is measured - when the widths moved since
    // they were laid out. So does the strip of numbers grown by a digit, which moves every column.
    private void RelayRowsAndStripsIfWidthsMoved()
    {
        if (_laidOutWidths.Length != Columns.Count)
        {
            _laidOutWidths = new double[Columns.Count];
        }

        var moved = !_laidOutLeading.Equals(LeftStripsLeading);
        _laidOutLeading = LeftStripsLeading;
        for (var i = 0; i < Columns.Count; i++)
        {
            moved |= !_laidOutWidths[i].Equals(Columns[i].ActualWidth);
            _laidOutWidths[i] = Columns[i].ActualWidth;
        }

        if (!moved)
        {
            return;
        }

        // A row of a given height does not pass a change on, and its host tells the scroller how wide the table is.
        InvalidateRealizedRows();
        (ItemsHostPanel as IMeasurableComponent)?.InvalidateMeasure();
        RefreshStrips();
    }

    private bool _autoWidthGrew;
    private bool _measuringRows;
    private double[] _laidOutWidths = [];
    private double _laidOutLeading;

    /// <summary>Total width of the columns as the last pass sized them.</summary>
    public double ColumnsWidth { get; private set; }

    /// <summary>How wide the LEFT pinned zone is: the row numbers first, then the columns pinned left in their declared
    /// order, and the scrolling ones start after it. Zero when nothing is pinned there.</summary>
    public double FrozenWidth { get; private set; }

    /// <summary>How wide the RIGHT pinned zone is. Zero when nothing is pinned there.</summary>
    public double RightFrozenWidth { get; private set; }

    /// <summary>Slides the right-pinned columns from the content's end to the viewport's right edge; includes the scroll and
    /// is measured against the scroller's own extent.</summary>
    internal double RightPinShift
    {
        get
        {
            if (RightFrozenWidth <= 0) return 0;

            var travel = (_scroll?.ExtentSize.Width ?? ColumnsWidth) - (_scroll?.ViewportSize.Width ?? _viewportWidth);
            return travel <= 0 || double.IsInfinity(travel) ? 0 : Math.Min(0, HorizontalOffset - travel);
        }
    }

    /// <summary>Whether the row of column headers shows. Collapsed, the rows start at the top - a tree with columns
    /// whose meaning is plain without titles. The left strip is <see cref="ShowRowNumbers"/>.</summary>
    public static readonly AdamantiumProperty HeadersVisibilityProperty = AdamantiumProperty.Register(
        nameof(HeadersVisibility), typeof(Visibility), typeof(TreeDataGrid),
        new PropertyMetadata(Visibility.Visible, PropertyMetadataOptions.AffectsMeasure));

    public Visibility HeadersVisibility
    {
        get => GetValue<Visibility>(HeadersVisibilityProperty);
        set => SetValue(HeadersVisibilityProperty, value);
    }

    /// <summary>The left strip with the row's ordinal - and the handle for the row as a whole: pressing a number takes
    /// the row, pressing the corner takes the table. Off by default: a strip that costs a column of width is a choice,
    /// not a default.</summary>
    public static readonly AdamantiumProperty ShowRowNumbersProperty = AdamantiumProperty.Register(
        nameof(ShowRowNumbers), typeof(bool), typeof(TreeDataGrid),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsMeasure, OnShowRowNumbersChanged));

    public bool ShowRowNumbers
    {
        get => GetValue<bool>(ShowRowNumbersProperty);
        set => SetValue(ShowRowNumbersProperty, value);
    }

    /// <summary>How wide the number strip came out - as wide as the widest number REALIZED so far, so five digits are
    /// not clipped and two digits do not reserve five. Zero when the strip is off.</summary>
    public double RowNumberWidth { get; private set; }

    // What the WIDTH PASS is given: the measured width while the strip is shown, nought while it is not. The measured
    // number is stored either way, so switching the strip off and on again does not have to discover it a second time -
    // and the pass in which it was still being discovered is exactly when the numbers were drawn over the first column.
    internal double NumberStripLeading => ShowRowNumbers ? RowNumberWidth : 0;

    /// <summary>How wide the column of details toggles is. One number rather than a measured one: every toggle holds the
    /// same sign, so there is nothing to discover.</summary>
    public static readonly AdamantiumProperty RowDetailsToggleWidthProperty = AdamantiumProperty.Register(
        nameof(RowDetailsToggleWidth), typeof(Double), typeof(TreeDataGrid),
        new PropertyMetadata(28.0, PropertyMetadataOptions.AffectsMeasure));

    public Double RowDetailsToggleWidth
    {
        get => GetValue<Double>(RowDetailsToggleWidthProperty);
        set => SetValue(RowDetailsToggleWidthProperty, value);
    }

    // The toggles appear with the TEMPLATE and go with it: a column of handles that open nothing is a column that lies,
    // and asking a page to switch on both the template and the column would be asking it twice for one decision.
    internal double DetailsStripLeading => RowDetailsTemplate != null ? Math.Max(0, RowDetailsToggleWidth) : 0;

    // Everything standing to the LEFT of the first column - the toggles, then the numbers. The width pass is given this
    // one number, because the columns only need to know how much of the row is already spoken for.
    internal double LeftStripsLeading => DetailsStripLeading + NumberStripLeading;

    // Only ever GROWS within a scroll, exactly as an Auto column does: recomputing it downwards as rows come and go
    // makes the whole table breathe sideways under the pointer.
    internal void ReportRowNumberWidth(double desired)
    {
        if (!ShowRowNumbers || desired <= RowNumberWidth) return;

        RowNumberWidth = desired;
        _autoWidthGrew = true;

        // The width pass has already run with the old width, and the in-pass re-run only catches reports made while
        // this grid's measure is still on the stack - a virtualized row measured later is not.
        InvalidateMeasure();

        // ...and every strip placed by those same numbers, or they keep the offsets the OLD leading zone produced. The
        // rows move right by what the strip of numbers gained and nothing else does: scroll a table past its ten
        // thousandth row and the header, the totals and the field for a new record all stand a digit's width to the
        // left of the columns they belong to.
        RefreshStrips();
    }

    private static void OnShowRowNumbersChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not TreeDataGrid grid) return;

        // The width is NOT reset: the switch itself gives the row back to the columns (see NumberStripLeading), and
        // keeping the measured number is what lets the strip come back at the right size on the FIRST pass.
        grid.ResetAutoWidths();
        grid.InvalidateRealizedRows();
        grid.RefreshStrips();
    }

    /// <summary>How far the columns are scrolled sideways.</summary>
    public static readonly AdamantiumProperty HorizontalOffsetProperty = AdamantiumProperty.Register(
        nameof(HorizontalOffset), typeof(Double), typeof(TreeDataGrid),
        new PropertyMetadata(0.0, PropertyMetadataOptions.AffectsMeasure, OnHorizontalOffsetChanged));

    public Double HorizontalOffset
    {
        get => GetValue<Double>(HorizontalOffsetProperty);
        set => SetValue(HorizontalOffsetProperty, value);
    }

    private static void OnHorizontalOffsetChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not TreeDataGrid grid) return;
        grid.RefreshRealizedRows();
        grid.RefreshStrips();
    }

    private int _firstColumn;
    private int _lastColumn = -1;
    private double _viewportWidth;

    // How wide the table can be SEEN, which is not how wide it is. Anything that belongs to no column - a record's
    // details panel - is laid out against this, so it fills the view instead of the whole scrollable content.
    internal double ViewportWidth => _scroll?.ViewportSize.Width ?? _viewportWidth;

    /// <summary>The selected cells, as rectangles. Settable from a view-model, which is the point: highlighting search
    /// hits or bad values, and restoring a selection on the way back to a tab, are things a grid normally cannot be
    /// asked to do from the model at all.</summary>
    public DataGridSelection SelectedCells { get; } = new();

    /// <summary>Row of the cell the keyboard is on, or -1.</summary>
    public int ActiveRow { get; private set; } = -1;

    /// <summary>Column of the cell the keyboard is on, or -1.</summary>
    public int ActiveColumn { get; private set; } = -1;

    private int _anchorRow = -1;
    private int _anchorColumn = -1;

    /// <summary>Puts the keyboard on a cell and, unless told otherwise, makes it the whole selection - a plain click.
    /// The ACTIVE cell is separate from the selection, as in a spreadsheet: it moves inside a selected block without
    /// clearing it.</summary>
    public void SelectCell(int row, int column, bool extend = false, bool add = false)
    {
        var rowCount = Rows?.Count ?? 0;
        if (row < 0 || row >= rowCount || column < 0 || column >= Columns.Count) return;

        // Leaving a cell IS leaving its editor, so a refused value has to be answered HERE as well as on the commit.
        // Asked only at the funnel every gesture passes through - a press, a drag, an arrow key - because a block
        // honored by some of them and not others is a table with two current cells at once. Focus goes back to the
        // editor: the pointer took it on its way out, and an open editor without the caret cannot be answered.
        if (IsEditing && (row != EditingRow || column != EditingColumn) && !CommitEdit())
        {
            CellFor(EditingRow, EditingColumn)?.FocusEditor();
            return;
        }

        // In FullRow the click still lands on a cell - it just takes the whole row. Answered HERE, at the one funnel
        // every gesture passes through (a press, a drag, an arrow key), so the mode cannot hold for some of them.
        if (SelectionUnit == DataGridSelectionUnit.FullRow)
        {
            ActiveColumn = column;
            SelectRow(row, extend, add);
            return;
        }

        if (extend && _anchorRow >= 0)
        {
            SelectedCells.ExtendTo(_anchorRow, _anchorColumn, row, column);
        }
        else if (add)
        {
            SelectedCells.Add(new CellRange(row, column, row, column));
            _anchorRow = row;
            _anchorColumn = column;
        }
        else
        {
            SelectedCells.Set(new CellRange(row, column, row, column));
            _anchorRow = row;
            _anchorColumn = column;
        }

        ActiveRow = row;
        ActiveColumn = column;
        RefreshCellSelectionVisuals();
    }

    /// <summary>Selects whole rows - a click on a row header.</summary>
    public void SelectRows(int firstRow, int lastRow, bool add = false)
    {
        if (Columns.Count == 0) return;
        var range = new CellRange(firstRow, 0, lastRow, Columns.Count - 1);
        if (add) SelectedCells.Add(range); else SelectedCells.Set(range);
        RefreshCellSelectionVisuals();
    }

    /// <summary>What a click takes: one cell, or the whole row it landed in. Cell by default - this table is a sheet
    /// of values first - and a list of records asks for <see cref="DataGridSelectionUnit.FullRow"/>.</summary>
    public static readonly AdamantiumProperty SelectionUnitProperty = AdamantiumProperty.Register(
        nameof(SelectionUnit), typeof(DataGridSelectionUnit), typeof(TreeDataGrid),
        new PropertyMetadata(DataGridSelectionUnit.Cell));

    public DataGridSelectionUnit SelectionUnit
    {
        get => GetValue<DataGridSelectionUnit>(SelectionUnitProperty);
        set => SetValue(SelectionUnitProperty, value);
    }

    private readonly DataGridEditHistory _history = new();

    /// <summary>How many acts the table can take back. ZERO turns the history off and stops it recording anything -
    /// which is the honest way to say no to it: a history that is recorded and refused is a list nobody can reach.</summary>
    public int UndoLimit
    {
        get => _history.Limit;
        set
        {
            _history.Limit = Math.Max(0, value);
            if (_history.Limit == 0) _history.Clear();
        }
    }

    /// <summary>Whether there is anything to take back.</summary>
    public bool CanUndo => _history.CanUndo;

    /// <summary>Whether anything taken back can be done again.</summary>
    public bool CanRedo => _history.CanRedo;

    /// <summary>Takes back the last thing the table did to the data - a cell, a paste, a record added or removed. False
    /// when there is nothing to take back, or when the cell standing open will not let go.</summary>
    public bool Undo() => StepHistory(undo: true);

    /// <summary>Does again what was last taken back.</summary>
    public bool Redo() => StepHistory(undo: false);

    /// <summary>Forgets everything recorded so far - what an application calls when the data underneath was replaced by
    /// something the table never watched change.</summary>
    public void ClearHistory() => _history.Clear();

    private bool StepHistory(bool undo)
    {
        // The open editor holds a value that is not in the record yet. Letting it go FIRST keeps the history in the
        // order the user made it, and a refusal stops the whole thing rather than undoing around it.
        if (IsEditing && !CommitEdit()) return false;

        if (!(undo ? _history.Undo(out var structural) : _history.Redo(out structural))) return false;

        // A record came or went: the flat list is not the same list. A value changed: the same rows, read again.
        if (structural) Refresh();
        else
        {
            RefreshRealizedRows();
            InvalidateTotals();
        }

        return true;
    }

    /// <summary>Everything the table holds. ONE rectangle and not a range per row: the selection is held as ranges, and
    /// a table of ten thousand rows would otherwise buy ten thousand of them for a single keystroke.</summary>
    public void SelectAll()
    {
        var rowCount = Rows?.Count ?? 0;
        if (rowCount == 0 || Columns.Count == 0) return;

        SelectedCells.Set(new CellRange(0, 0, rowCount - 1, Columns.Count - 1));
        _anchorRow = ActiveRow < 0 ? 0 : ActiveRow;
        _anchorColumn = ActiveColumn < 0 ? 0 : ActiveColumn;
        RefreshCellSelectionVisuals();
    }

    /// <summary>Selects whole columns - a click on a column header. One rectangle however many rows there are.</summary>
    public void SelectColumns(int firstColumn, int lastColumn, bool add = false)
    {
        var rowCount = Rows?.Count ?? 0;
        if (rowCount == 0) return;
        var range = new CellRange(0, firstColumn, rowCount - 1, lastColumn);
        if (add) SelectedCells.Add(range); else SelectedCells.Set(range);
        RefreshCellSelectionVisuals();
    }

    /// <summary>Moves the keyboard by a step, optionally dragging the selection with it (Shift+arrows); clamped at the
    /// edges. By INDEX, not by walking realized containers - the neighbor at the edge of the window has none.</summary>
    public void MoveActive(int rowStep, int columnStep, bool extend = false)
    {
        var rows = Rows;
        var rowCount = rows?.Count ?? 0;
        if (rowCount == 0 || Columns.Count == 0) return;

        var row = ActiveRow < 0 ? 0 : Math.Clamp(ActiveRow + rowStep, 0, rowCount - 1);
        var column = ActiveColumn < 0 ? 0 : Math.Clamp(ActiveColumn + columnStep, 0, Columns.Count - 1);

        // A caption or details panel has no cells, so the keyboard takes the row and ActiveColumn stays, to land back in it.
        if (!HoldsCells(rows[row].Node))
        {
            if (!extend) SelectedCells.Clear();
            ActiveRow = row;
            RefreshCellSelectionVisuals();
            ScrollIntoView(row);
            return;
        }

        SelectCell(row, column, extend);

        // A walk that leaves the table where it was is a walk out of sight: the active cell is the one thing the
        // keyboard has to keep on screen, and the table is taller and wider than the view by design.
        ScrollIntoView(row, column);
    }

    /// <summary>The whole of what Enter means in a table: finish what is open, then step the frame down - back up with
    /// Shift. Stated ONCE because two things ask for it: the grid's own key handling, and a text editor, which raises
    /// its Enter as an event of its own and consumes the key before the grid ever sees it.</summary>
    private bool OwnsEnter(object source)
    {
        for (var node = source as IUIComponent; node != null; node = node.VisualParent)
        {
            if (node is DataGridCell cell)
            {
                return ReferenceEquals(cell, source) || cell.IsEditing;
            }

            if (ReferenceEquals(node, this))
            {
                return ReferenceEquals(node, source);
            }
        }

        return false;
    }

    internal bool FinishEditAndStep(bool back)
    {
        // The strip MAKES THE RECORD and goes no further: there is no cell below a record that does not exist yet, and
        // the strip is where the next one gets typed anyway.
        if (!IsEditing && _emptyRow is { IsFilling: true })
        {
            return CommitEdit();
        }

        // A refusal keeps the cell AND the key: stepping off it is exactly what was refused.
        if (IsEditing && !CommitEdit()) return true;

        return StepActiveRow(back ? -1 : 1);
    }

    /// <summary>Moves the ACTIVE frame one row, leaving the selection where it is. That separation is the point of
    /// having a frame at all: Enter walks down a column of a rectangle already taken without losing the rectangle. A
    /// single cell is not a rectangle - there the frame and the selection are one thing and travel together.</summary>
    public bool StepActiveRow(int delta)
    {
        var rows = Rows;
        if (rows == null || rows.Count == 0 || Columns.Count == 0 || delta == 0) return false;

        // Nothing is current yet: the key puts the frame ON the table rather than stepping from nowhere.
        if (ActiveRow < 0 || ActiveColumn < 0)
        {
            SelectCell(0, 0);
            ScrollIntoView(0, 0);
            return true;
        }

        var row = ActiveRow;
        do
        {
            row += delta;
        }
        while (row >= 0 && row < rows.Count && !HoldsCells(rows[row].Node));

        // Spent at the ends rather than passed on: the table is what the key was aimed at either way.
        if (row < 0 || row >= rows.Count) return true;

        if (IsBlockTaken())
        {
            ActiveRow = row;
            RefreshCellSelectionVisuals();
        }
        else
        {
            SelectCell(row, ActiveColumn);
        }

        ScrollIntoView(row, ActiveColumn);
        return true;
    }

    private bool IsBlockTaken()
    {
        var ranges = SelectedCells.Ranges;
        if (ranges.Count > 1) return true;
        if (ranges.Count == 0) return false;

        return ranges[0].FirstRow != ranges[0].LastRow || ranges[0].FirstColumn != ranges[0].LastColumn;
    }

    /// <summary>One cell along, wrapping into the next row at the end of one and stopping at the table's ends. What Tab
    /// does: the strip for a new record walks its own fields, the table walks its cells, and an edit that was open
    /// travels with the step - filling a table in means typing, stepping, typing.</summary>
    public bool StepCell(int delta)
    {
        if (delta == 0) return false;
        if (_emptyRow is { IsEditing: true }) return _emptyRow.Step(delta);

        var rows = Rows;
        if (rows == null || rows.Count == 0 || Columns.Count == 0) return false;

        // A refusal spends the key rather than passing it on: the cell would not let the value go, and stepping off it
        // is exactly what it refused.
        var wasEditing = IsEditing;
        if (wasEditing && !CommitEdit()) return true;

        var row = Math.Clamp(ActiveRow < 0 ? 0 : ActiveRow, 0, rows.Count - 1);
        var column = ActiveColumn < 0 ? 0 : ActiveColumn;

        while (true)
        {
            column += delta;

            if (column < 0 || column >= Columns.Count)
            {
                var next = row + delta;
                if (next < 0 || next >= rows.Count) return true;

                row = next;
                column = delta > 0 ? -1 : Columns.Count;
                continue;
            }

            // A caption or a details panel holds no cells: the step passes OVER it rather than landing on a row that
            // has nothing to land on.
            if (!HoldsCells(rows[row].Node))
            {
                var over = row + delta;
                if (over < 0 || over >= rows.Count) return true;

                row = over;
                column = delta > 0 ? -1 : Columns.Count;
                continue;
            }

            if (!Columns[column].IsShown) continue;

            SelectCell(row, column);
            ScrollIntoView(row, column);
            if (wasEditing) BeginEdit(row, column);
            return true;
        }
    }

    // A printable character on the active cell OPENS its editor and goes in as the first thing typed - how every
    // spreadsheet has always worked, and the difference between a table you can fill in and one you have to be shown
    // how to fill in. F2 and the double-click stay: they are how you open a cell to AMEND what it holds rather than
    // replace it.
    private void OnTextInput(object sender, TextInputEventArgs e)
    {
        if (e.Handled || IsEditing || _emptyRow is { IsEditing: true }) return;
        if (string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0])) return;

        // AFTER the edit is opened, and it has to be: opening one detaches whatever editor the cell had, and detaching
        // clears the edited value - a seed written first would be wiped by the very call that asks for it.
        if (!BeginEdit(ActiveRow, ActiveColumn)) return;

        var cell = CellFor(ActiveRow, ActiveColumn);
        if (cell != null) cell.PendingText = e.Text;
        e.Handled = true;
    }

    /// <summary>Walks the table with the arrows, Shift extending from the anchor; on a caption and in the expander's column,
    /// Left and Right first close and open the row. False for other keys.</summary>
    public bool Walk(Key key, bool extend = false)
    {
        var rows = Rows;
        if (rows == null || rows.Count == 0) return false;

        if (ActiveRow >= 0 && ActiveRow < rows.Count && rows[ActiveRow].Node is DataGridGroup)
        {
            switch (key)
            {
                case Key.RightArrow when !rows[ActiveRow].IsExpanded:
                    ExpandRow(rows[ActiveRow]);
                    return true;

                case Key.LeftArrow when rows[ActiveRow].IsExpanded:
                    CollapseRow(rows[ActiveRow]);
                    return true;

                // Open already: sideways means IN, which is the row after it. Closed already: OUT, which is the row
                // before. Walking the columns is what the other rows do and there are no columns here.
                case Key.RightArrow:
                    MoveActive(1, 0, extend);
                    return true;

                case Key.LeftArrow:
                    MoveActive(-1, 0, extend);
                    return true;
            }
        }

        if (!extend && StandsOnExpander())
        {
            switch (key)
            {
                case Key.RightArrow when rows[ActiveRow] is { HasChildren: true, IsExpanded: false } shut:
                    ExpandRow(shut);
                    return true;

                case Key.LeftArrow when rows[ActiveRow].IsExpanded:
                    CollapseRow(rows[ActiveRow]);
                    return true;
            }
        }

        switch (key)
        {
            case Key.UpArrow: MoveActive(-1, 0, extend); return true;
            case Key.DownArrow: MoveActive(1, 0, extend); return true;
            case Key.LeftArrow: MoveActive(0, -1, extend); return true;
            case Key.RightArrow: MoveActive(0, 1, extend); return true;
            default: return false;
        }
    }

    private bool StandsOnExpander()
    {
        if (ActiveRow < 0 || ActiveRow >= Rows.Count || !HoldsCells(Rows[ActiveRow].Node)) return false;

        // Whole rows are walked there, and which column the frame is in is not seen.
        if (SelectionUnit == DataGridSelectionUnit.FullRow) return true;

        return ActiveColumn >= 0 && ActiveColumn < Columns.Count && ReferenceEquals(Columns[ActiveColumn], ExpanderColumn);
    }

    /// <summary>Takes the whole row - what pressing its number does. A row is a RECTANGLE across every column, which is
    /// what selection already is here. <paramref name="extend"/> is Shift, <paramref name="add"/> is Ctrl.</summary>
    public void SelectRow(int row, bool extend = false, bool add = false)
    {
        var rows = Rows;
        if (rows == null || row < 0 || row >= rows.Count || Columns.Count == 0) return;

        var last = Columns.Count - 1;
        if (extend && _anchorRow >= 0)
        {
            SelectedCells.Set(new CellRange(Math.Min(_anchorRow, row), 0, Math.Max(_anchorRow, row), last));
        }
        else
        {
            var range = new CellRange(row, 0, row, last);
            if (add) SelectedCells.Add(range); else SelectedCells.Set(range);
            _anchorRow = row;
            _anchorColumn = 0;
        }

        ActiveRow = row;
        RefreshCellSelectionVisuals();
    }

    /// <summary>Whether every column of this row is taken - what the number strip shows as a selected row.</summary>
    /// <summary>Takes a row out of the selection, leaving every other cell selected.</summary>
    public void DeselectRow(int row)
    {
        if (row < 0 || Columns.Count == 0) return;

        SelectedCells.Remove(new CellRange(row, 0, row, Columns.Count - 1));
        RefreshCellSelectionVisuals();
    }

    /// <summary>Takes one cell out of the selection - its whole row in <see cref="DataGridSelectionUnit.FullRow"/>.</summary>
    public void DeselectCell(int row, int column)
    {
        if (SelectionUnit == DataGridSelectionUnit.FullRow)
        {
            DeselectRow(row);
            return;
        }

        SelectedCells.Remove(new CellRange(row, column, row, column));
        RefreshCellSelectionVisuals();
    }

    internal bool IsRowFullySelected(int row)
    {
        if (row < 0 || Columns.Count == 0) return false;

        for (var column = 0; column < Columns.Count; column++)
        {
            if (!SelectedCells.Contains(row, column)) return false;
        }

        return true;
    }

    public void SelectAllCells()
    {
        var rowCount = Rows?.Count ?? 0;
        if (rowCount == 0 || Columns.Count == 0) return;
        SelectedCells.Set(new CellRange(0, 0, rowCount - 1, Columns.Count - 1));
        RefreshCellSelectionVisuals();
    }

    /// <summary>A row container reporting a click. It knows its column; only the grid knows which ROW index that
    /// container currently stands for, and the index is what the selection is made of.</summary>
    internal void SelectCellFromRow(DataGridRow container, int column, bool extend, bool add)
    {
        var index = ItemContainerGenerator.IndexFromContainer(container);
        if (index >= 0) SelectCell(index, column, extend, add);
    }

    internal void BeginEditFromRow(DataGridRow container, int column)
    {
        var index = ItemContainerGenerator.IndexFromContainer(container);
        if (index >= 0) BeginEdit(index, column);
    }

    /// <summary>Whether the pointer is dragging a selection out - pressed on one cell and still down.</summary>
    public bool IsDragSelecting { get; private set; }

    private bool _dragAdds;

    internal void BeginDragSelect(bool adds)
    {
        IsDragSelecting = true;
        _dragAdds = adds;
    }

    internal void EndDragSelect() => IsDragSelecting = false;

    // Dragging EXTENDS from the cell the press landed on - the anchor - so the block follows the pointer in every
    // direction and shrinks again when it comes back, which is what a spreadsheet does.
    internal void DragSelectFromRow(DataGridRow container, int column)
    {
        if (!IsDragSelecting) return;

        var index = ItemContainerGenerator.IndexFromContainer(container);
        if (index < 0 || (index == ActiveRow && column == ActiveColumn)) return;

        SelectCell(index, column, extend: true, add: _dragAdds);
    }

    internal void ToggleFromRow(DataGridRow container, int column)
    {
        var index = ItemContainerGenerator.IndexFromContainer(container);
        if (index >= 0) ToggleCell(index, column);
    }

    /// <summary>Flips a boolean cell and writes it, in one gesture. Goes through the ordinary edit - the read-only
    /// checks, the events and the provider are the same ones a typed edit answers to; only the editor is skipped,
    /// because a check box has nothing to type into.</summary>
    public bool ToggleCell(int row, int column)
    {
        if (!BeginEdit(row, column)) return false;

        var cell = CellFor(row, column);
        if (cell != null) cell.EditedValue = cell.Content as bool? is true ? false : true;

        return CommitEdit();
    }

    /// <summary>What a copy would put on the clipboard, up to date as the selection changes - so a view can show it
    /// without a command. Big selections report their size instead of their contents: building a string for a million
    /// cells to display it is not something a selection change should do.</summary>
    public string SelectionText { get; private set; } = string.Empty;

    private const int TextPreviewLimit = 500;

    private void UpdateSelectionText()
    {
        if (!SelectedCells.TryGetBounds(out var bounds))
        {
            SelectionText = string.Empty;
            return;
        }

        var cells = (long)(bounds.LastRow - bounds.FirstRow + 1) * (bounds.LastColumn - bounds.FirstColumn + 1);
        SelectionText = cells > TextPreviewLimit
            ? $"{cells} cells selected"
            : GetSelectionAsText();
    }

    // Only the realized cells can show anything; the rest carry their state in the ranges and pick it up when built.
    private void RefreshCellSelectionVisuals()
    {
        UpdateSelectionText();

        foreach (var index in ItemContainerGenerator.RealizedIndices)
        {
            if (ItemContainerGenerator.ContainerFromIndex(index) is not DataGridRow row) continue;
            for (var column = 0; column < Columns.Count; column++)
            {
                if (row.CellAt(column) is not { } cell) continue;

                // The cell being EDITED is never drawn as selected: the selection fill would sit over the editor, and
                // what you are typing into has to be the thing you can see.
                cell.IsSelected = SelectedCells.Contains(index, column) && !cell.IsEditing;
                cell.IsActive = index == ActiveRow && column == ActiveColumn;
            }

            // A caption holds no cells, so the keyboard being ON it is the row's own state - there is nothing else here
            // to carry it, and a walk that showed nothing would be a walk into the dark.
            row.IsSelected = row.Group != null && index == ActiveRow;

            row.RefreshNumberSelection();
        }

        // Every change of the selection or the active cell comes through here: SelectedItem and SelectedItems follow it.
        SyncSelectedItem();
        SyncSelectedItems();
    }

    /// <summary>The grid owns the keys that drive walking and editing: the arrows move the active cell (Shift extends
    /// from the anchor), F2 opens it, Escape leaves an edit without writing - and, with nothing open, takes the search
    /// strip away. Enter from the grid, a cell or an open cell's editor finishes the edit and steps a row; one from a field
    /// of a cell's template or of a row's details is left to that field.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;

        var alt = (e.Modifiers & (InputModifiers.LeftAlt | InputModifiers.RightAlt)) != 0;
        var control = !alt && (e.Modifiers & (InputModifiers.LeftControl | InputModifiers.RightControl)) != 0;
        var shift = (e.Modifiers & (InputModifiers.LeftShift | InputModifiers.RightShift)) != 0;

        // The four arrows are ONE gesture with four labels, so they are asked as one: a switch of four cases each with
        // its own guard would say four things about a table that only walks.
        if (!IsEditing && Walk(e.Key, shift))
        {
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case Key.F2 when !IsEditing:
                e.Handled = BeginEdit(ActiveRow, ActiveColumn);
                break;

            // Tab is the NEXT CELL here, not the next control. A table is a grid of fields, and the key that walks
            // fields is the one everybody reaches for; left to the ordinary tab order it stepped out of the table
            // altogether, taking a half-filled record with it. Claimed while the event is still passing through the
            // grid, so the navigation at the root never sees it.
            case Key.Tab:
                e.Handled = StepCell(shift ? -1 : 1);
                break;

            // The grid answers for Enter, not only the text editor: a single-line field raises EnterPressed of its own
            // and a list does not, so an edit made ENTIRELY of a choice had no explicit way to be finished at all.
            case Key.Enter when OwnsEnter(e.OriginalSource):
                e.Handled = ActivateOnEnter() || FinishEditAndStep(shift);
                break;

            case Key.A when control && !IsEditing:
                SelectAll();
                e.Handled = true;
                break;

            // Shift+Ctrl+Z is the same gesture as Ctrl+Y - both are what people press, and a table that answers only
            // one of them is a table half the room cannot undo in.
            case Key.Z when control && shift:
            case Key.Y when control:
                e.Handled = Redo();
                break;

            case Key.Z when control:
                e.Handled = Undo();
                break;

            case Key.Escape when IsEditing || _emptyRow is { IsFilling: true }:
                CancelEdit();
                e.Handled = true;
                break;

            // AFTER the edit case, and that order is the whole rule: Escape leaves the innermost thing you are in, so an
            // open editor goes first and the strip only when there is no editor left to leave. The key reaches here from
            // the search field too - it travels up through every element, and the field does not claim it - so one case
            // covers both "focus is in the strip" and "focus is in the table".
            case Key.Escape when ShowSearchPanel:
                SetCurrentValue(ShowSearchPanelProperty, false);
                e.Handled = true;
                break;

            case Key.C when control && !IsEditing:
                e.Handled = CopySelection();
                break;

            case Key.V when control && !IsEditing:
                e.Handled = PasteSelection();
                break;

            case Key.Delete when !IsEditing && !control && !shift:
                e.Handled = DeleteSelectedRows();
                break;

            case Key.Insert when !IsEditing && !control && !shift:
                e.Handled = AddRow() != null;
                break;
        }
    }

    /// <summary>Puts the selected cells on the clipboard as tab-separated text - the shape a spreadsheet, a database
    /// tool and a text editor all read. False when there was nothing selected.</summary>
    public bool CopySelection()
    {
        var text = GetSelectionAsText();
        if (string.IsNullOrEmpty(text)) return false;

        Clipboard.SetText(text);
        return true;
    }

    /// <summary>Row being edited, or -1.</summary>
    public int EditingRow { get; private set; } = -1;

    /// <summary>Column being edited, or -1.</summary>
    public int EditingColumn { get; private set; } = -1;

    /// <summary>Whether a cell is open for editing. A real property, not a computed one, because a view-model binds to
    /// it - a plain CLR property would look bindable and quietly never resolve.</summary>
    public static readonly AdamantiumProperty IsEditingProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(IsEditing), typeof(bool), typeof(TreeDataGrid), new PropertyMetadata(false));

    public bool IsEditing
    {
        get => GetValue<bool>(IsEditingProperty);
        private set => SetReadOnlyValue(IsEditingProperty, value);
    }

    public event EventHandler<DataGridCellEditEventArgs> CellEditBeginning;

    public event EventHandler<DataGridCellEditEventArgs> CellEditEnding;

    /// <summary>Puts one cell into edit. Refused when the cell is read-only - by its column or by the view-model - or when
    /// a handler says no.</summary>
    public bool BeginEdit(int row, int column)
    {
        if (IsEditing && !CommitEdit()) return false;

        var rows = Rows;
        if (rows == null || row < 0 || row >= rows.Count || column < 0 || column >= Columns.Count) return false;

        var item = rows[row].Node;
        var dataColumn = Columns[column];

        if (IsCellReadOnly(dataColumn, item)) return false;

        var args = new DataGridCellEditEventArgs(item, dataColumn);
        CellEditBeginning?.Invoke(this, args);
        if (args.Cancel) return false;

        EditingRow = row;
        EditingColumn = column;
        _editedColumn = dataColumn;
        IsEditing = true;
        RefreshEditingCell();
        return true;
    }

    // Leaving a table cell saves it; leaving the new-record strip neither creates a record nor empties the strip (Escape
    // does that, a commit creates).
    internal void FinishEditOnFocusLoss()
    {
        if (_emptyRow is { IsEditing: true }) _emptyRow.Close();
        else if (IsEditing) CommitEdit();
    }

    // Choosing from a list is a VALUE, not a decision to create one. In a cell of the table the row already exists and
    // the choice IS the whole edit, so it saves. In the strip it waits: picking your way down a dropdown would
    // otherwise leave a record behind at every step, and only Enter says the record was meant.
    internal void FinishEditOnChoice()
    {
        if (_emptyRow is { IsEditing: true }) return;
        if (IsEditing) CommitEdit();
    }

    /// <summary>Writes what the editor holds and leaves edit mode. False means the write was refused - by a handler or by
    /// the view-model - and the cell stays in edit with what the user typed, which is what validation looks like here.</summary>
    public bool CommitEdit()
    {
        // The strip for a new record commits through here too: one entry point, so an application that closes an edit
        // does not have to know WHICH of the two was open.
        if (!IsEditing && _emptyRow is { IsFilling: true })
        {
            return _emptyRow.Commit();
        }

        return CommitCellEdit();
    }

    private bool CommitCellEdit()
    {
        if (!IsEditing) return true;

        if (CellFor(EditingRow, EditingColumn) is not { } cell)
        {
            EndEdit();
            return true;
        }

        if (!WriteCell(EditingRow, EditingColumn, cell.ValueForCommit()))
        {
            return false;
        }

        // A template column's editor binds the row itself: what waits on the commit is written now, never on a cancel.
        cell.WriteExplicitBindings();
        EndEdit();
        return true;
    }

    /// <summary>Writes <paramref name="value"/> into a cell the way committing its edit does - <see cref="CellEditEnding"/>,
    /// a blocking rule, the write through the column - for an edit that has no editor open, such as automation's. False
    /// means the write was refused.</summary>
    internal bool WriteCell(int row, int column, object value)
    {
        var item = Rows[row].Node;
        var dataColumn = Columns[column];
        if (ReferenceEquals(value, AdamantiumProperty.UnsetValue)) return false;

        var args = new DataGridCellEditEventArgs(item, dataColumn, value);
        CellEditEnding?.Invoke(this, args);
        if (args.Cancel) return false;

        // BLOCKING asks the rule BEFORE the write, because after it the record holds the very value that is refused and
        // there would be nothing left to refuse. The cell keeps the message for as long as it holds on: an editor that
        // will not let go and does not say why is a table that has simply stopped working.
        if (ValidationMode == DataGridValidationMode.Block
            && dataColumn.Refuses(args.Value, item) is { Length: > 0 } refused)
        {
            var held = CellFor(row, column);
            if (held != null) held.Refusal = refused;
            return false;
        }

        return WriteThroughColumn(dataColumn, item, args.Value);
    }

    /// <summary>Whether a cell refuses editing, by its column or its row's own answer.</summary>
    internal bool IsCellReadOnly(int row, int column) =>
        Rows is { } rows && row >= 0 && row < rows.Count && column >= 0 && column < Columns.Count
            ? IsCellReadOnly(Columns[column], rows[row].Node)
            : true;

    /// <summary>Leaves edit mode without writing anything.</summary>
    public void CancelEdit()
    {
        if (!IsEditing && _emptyRow is { IsFilling: true })
        {
            _emptyRow.Cancel();
            return;
        }

        if (!IsEditing) return;
        EndEdit();
    }

    private void EndEdit()
    {
        // The refusal was about an editor that is closing: leaving it behind would mark a cell for a value it no longer
        // holds, and the next row recycled onto that carrier would inherit the complaint.
        var held = CellFor(EditingRow, EditingColumn);
        if (held != null) held.Refusal = null;

        EditingRow = -1;
        EditingColumn = -1;
        _editedColumn = null;
        IsEditing = false;
        RefreshEditingCell();
        RefreshRealizedRows();
        Focus();
    }

    private void FinishEditOfShiftedColumn()
    {
        var at = Columns.IndexOf(_editedColumn);
        var cell = CellFor(EditingRow, EditingColumn);
        if (at >= 0 && cell != null && !WriteCell(EditingRow, at, cell.ValueForCommit())
            && CellFor(EditingRow, at) is { } marked)
        {
            marked.Refusal = null;
        }

        // A commit as much as Enter's: what the editor's own bindings wait on is written too.
        cell?.WriteExplicitBindings();
        EndEdit();
    }

    // A template column writes through its OWN two-way bindings - as the user types, or bound Explicit as the edit is
    // committed - so there is nothing left here to write and refusing would leave the cell stuck in edit.
    // EVERY value the table writes goes through here, which is what makes one history of it: the editor, the paste and
    // the placeholder all arrive at this line, and a fourth way of writing would have to as well.
    private bool WriteThroughColumn(DataGridColumn column, object item, object value)
    {
        if (column.Binding == null) return true;

        // Read BEFORE and AFTER off the object rather than remembering what was handed in: what the object took is the
        // only thing putting it back can be expected to restore, converters and refusals included.
        var before = _history.Limit > 0 && !_history.IsApplying ? column.Read(column.Binding, item) : null;
        if (!column.Write(item, value)) return false;

        if (_history.Limit > 0)
        {
            _history.Record(new DataGridValueEdit(column, item, before, column.Read(column.Binding, item)));
        }

        return true;
    }

    /// <summary>Whether this one cell refuses editing: the column first, then the row's own answer through
    /// <see cref="DataGridColumn.IsReadOnlyBinding"/>.</summary>
    private static bool IsCellReadOnly(DataGridColumn column, object item) =>
        column.IsReadOnly
        || (column.IsReadOnlyBinding != null && column.Read(column.IsReadOnlyBinding, item) as bool? == true);

    private void RefreshEditingCell()
    {
        foreach (var index in ItemContainerGenerator.RealizedIndices)
        {
            if (ItemContainerGenerator.ContainerFromIndex(index) is not DataGridRow row) continue;
            for (var column = 0; column < Columns.Count; column++)
            {
                if (row.CellAt(column) is { } cell) cell.IsEditing = index == EditingRow && column == EditingColumn;
            }
        }

        RefreshCellSelectionVisuals();
    }

    internal DataGridCell CellFor(int row, int column) =>
        ItemContainerGenerator.ContainerFromIndex(row) is DataGridRow container ? container.CellAt(column) : null;

    /// <summary>What the selection would put on the clipboard: tabs between columns, newlines between rows. Walks the
    /// BOUNDING rectangle so disjoint ranges line up; a cell inside the bounds but outside every range comes out
    /// empty.</summary>
    public string GetSelectionAsText()
    {
        if (!SelectedCells.TryGetBounds(out var bounds) || Rows is not { } rows) return string.Empty;

        var text = new StringBuilder();
        var first = true;
        for (var row = bounds.FirstRow; row <= bounds.LastRow && row < rows.Count; row++)
        {
            if (!HoldsCells(rows[row].Node)) continue;

            if (!first) text.Append('\n');
            first = false;

            var leading = true;
            for (var column = bounds.FirstColumn; column <= bounds.LastColumn && column < Columns.Count; column++)
            {
                if (!Columns[column].IsShown) continue;

                if (!leading) text.Append('\t');
                leading = false;
                if (!SelectedCells.Contains(row, column)) continue;

                // What the column STANDS FOR, not what its cell is handed. A template column's cell is handed the ROW
                // itself, so that its template can bind against it - putting that on the clipboard writes out a type
                // name. The column says what it means through SortMemberPath, which is what a sort, a search and the
                // export all already ask it.
                text.Append(Quoted(Columns[column].TextOf(ValueOf(Columns[column], rows[row].Node))));
            }
        }

        return text.ToString();
    }

    /// <summary>Pastes the clipboard from the selection's top-left (or the active cell), each value through
    /// <see cref="CellEditEnding"/> and the column's binding; the table does not grow. False when nothing was taken.</summary>
    public bool PasteSelection()
    {
        if (IsEditing && !CommitEdit()) return false;

        var block = Split(Clipboard.GetText());
        if (block.Count == 0 || Rows is not { } rows) return false;

        var anchor = SelectedCells.TryGetBounds(out var bounds)
            ? bounds
            : new CellRange(ActiveRow, ActiveColumn, ActiveRow, ActiveColumn);

        if (anchor.FirstRow < 0 || anchor.FirstColumn < 0) return false;

        var written = 0;
        var lastRow = anchor.FirstRow;
        var lastColumn = anchor.FirstColumn;
        var row = anchor.FirstRow;

        // ONE act, however many cells it fills: one paste is one thing the user did, and one Ctrl+Z is what they reach
        // for afterwards.
        _history.Begin();

        foreach (var line in block)
        {
            // Rows and columns that hold no record are STEPPED OVER and consume no line of the clipboard: a caption
            // between two records is the table's own furniture, and a paste of three lines means the next three records.
            // The placeholder is stepped over too - pasting does not CREATE records, it fills the ones that are there.
            while (row < rows.Count && !HoldsCells(rows[row].Node)) row++;
            if (row >= rows.Count) break;

            var item = rows[row].Node;
            var column = anchor.FirstColumn;

            foreach (var field in line)
            {
                while (column < Columns.Count && !Columns[column].IsShown) column++;
                if (column >= Columns.Count) break;

                if (Accept(item, Columns[column], field)) written++;
                lastRow = row;
                lastColumn = Math.Max(lastColumn, column);
                column++;
            }

            row++;
        }

        _history.End();

        if (written == 0) return false;

        SelectedCells.Set(new CellRange(anchor.FirstRow, anchor.FirstColumn, lastRow, lastColumn));
        RefreshRealizedRows();
        RefreshCellSelectionVisuals();
        return true;
    }

    // A template column has no binding of its own, so there is nowhere to put a pasted value: its editor writes through
    // the TEMPLATE's bindings, and there is no editor here. Refused rather than accepted-and-dropped.
    private bool Accept(object item, DataGridColumn column, string text)
    {
        if (column.Binding == null || IsCellReadOnly(column, item)) return false;

        var read = column.ValueOfText(text, ValueOf(column, item));
        if (ReferenceEquals(read, AdamantiumProperty.UnsetValue)) return false;

        var args = new DataGridCellEditEventArgs(item, column, read);
        CellEditEnding?.Invoke(this, args);

        return !args.Cancel && WriteThroughColumn(column, item, args.Value);
    }

    // A group caption and a details panel have no cells at all: nothing to write into and nothing to walk to.
    private static bool HoldsCells(object node) => node is not DataGridGroup && node is not DataGridRowDetails;


    // Tabs and newlines are the format's own punctuation, so a value carrying one has to be quoted or it silently
    // becomes two fields. The same rule a spreadsheet uses on its way out, which is what makes the round trip hold.
    private static string Quoted(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (value.IndexOf('\t') < 0 && value.IndexOf('"') < 0
            && value.IndexOf('\n') < 0 && value.IndexOf('\r') < 0) return value;

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static List<string[]> Split(string text)
    {
        var block = new List<string[]>();
        if (string.IsNullOrEmpty(text)) return block;

        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            if (quoted)
            {
                if (c != '"') { field.Append(c); continue; }
                if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; continue; }
                quoted = false;
                continue;
            }

            switch (c)
            {
                // A quote OPENS a field only at its start; one in the middle of a value is just a character, which is
                // how a spreadsheet reads it too.
                case '"' when field.Length == 0:
                    quoted = true;
                    break;

                case '\t':
                    fields.Add(field.ToString());
                    field.Clear();
                    break;

                case '\r':
                    break;

                case '\n':
                    fields.Add(field.ToString());
                    field.Clear();
                    block.Add(fields.ToArray());
                    fields.Clear();
                    break;

                default:
                    field.Append(c);
                    break;
            }
        }

        // Text that ends with a line break has already closed its last line - nothing is left, and a blank row would be
        // one record of empties written over the table.
        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            block.Add(fields.ToArray());
        }

        return block;
    }

    /// <summary>Whether column <paramref name="index"/> has a cell on a realized row. Frozen columns always do; the
    /// rest depend on the scroll. No estimate is needed - every width is already known from the width pass.</summary>
    internal bool IsColumnRealized(int index)
    {
        if (index < 0 || index >= Columns.Count) return false;

        var column = Columns[index];
        if (!column.IsShown) return false;
        if (column.IsFrozen || IsEditing && index == EditingColumn)
        {
            return true;
        }
        return index >= _firstColumn && index <= _lastColumn;
    }

    // Which columns intersect the viewport, plus one either side so a partly-scrolled column never leaves a gap.
    private void UpdateColumnWindow(double viewport)
    {
        _viewportWidth = viewport;
        if (Columns.Count == 0)
        {
            _firstColumn = 0;
            _lastColumn = -1;
            return;
        }

        if (double.IsInfinity(viewport) || viewport <= 0)
        {
            _firstColumn = 0;
            _lastColumn = Columns.Count - 1;
            return;
        }

        // The pinned zone is NOT part of what scrolls: a scrolling column is visible when its offset falls in the
        // window that starts after that zone. Frozen columns are always realized anyway (IsColumnRealized), so they are
        // simply skipped here rather than measured against a window they do not live in.
        var from = HorizontalOffset + FrozenWidth;
        var to = from + Math.Max(0, viewport - FrozenWidth - RightFrozenWidth);

        var first = Columns.Count - 1;
        var last = 0;
        for (var i = 0; i < Columns.Count; i++)
        {
            var column = Columns[i];
            if (column.IsFrozen) continue;
            if (column.Offset + column.ActualWidth <= from || column.Offset >= to) continue;
            first = Math.Min(first, i);
            last = Math.Max(last, i);
        }

        var wasFirst = _firstColumn;
        var wasLast = _lastColumn;
        _firstColumn = Math.Max(0, first - 1);
        _lastColumn = Math.Min(Columns.Count - 1, last + 1);

        // Rows build cells from this column window in their own measure, so a moved window must re-measure them.
        if (_firstColumn != wasFirst || _lastColumn != wasLast) InvalidateRealizedRows();
    }

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        if (_totalsDirty)
        {
            _totalsDirty = false;
            RefreshTotals();
        }

        // The scroller's offset is RECONCILED here as well as pushed by its event: an event can be raised while the
        // offset it announces is still settling, and a header strip standing one scroll behind its rows is exactly what
        // that looks like. Reading it once a pass costs nothing and cannot be missed.
        if (_scroll != null && Math.Abs(ShownScrollX() - HorizontalOffset) > 0.01)
            HorizontalOffset = ShownScrollX();

        // ONE width pass for the whole grid, before anything is measured against it: the header and every row read these
        // same numbers. Two calculations are how a table's header and body drift apart. The width is the one the rows
        // are seen in - less what the template keeps beside them: its border, a vertical bar, the selector's rail.
        var seen = Math.Max(0, availableSize.Width - BesideRows());
        ColumnsWidth = DataGridColumnLayout.Arrange(Columns, seen, out var frozen, out var pinnedRight,
            LeftStripsLeading);
        FrozenWidth = frozen;
        RightFrozenWidth = pinnedRight;
        UpdateColumnWindow(seen);
        RelayRowsAndStripsIfWidthsMoved();

        _measuringRows = true;
        Size<double> desired;
        try
        {
            desired = base.MeasureOverride(availableSize);
        }
        finally
        {
            _measuringRows = false;
        }

        // A cell may have reported a wider Auto column than the pass assumed, and the rows have already been laid out
        // against the old number. Re-run the widths so this pass ends consistent instead of showing a torn frame.
        if (_autoWidthGrew)
        {
            _autoWidthGrew = false;
            ColumnsWidth = DataGridColumnLayout.Arrange(Columns, seen, out var regrown,
                out var regrownRight, LeftStripsLeading);
            FrozenWidth = regrown;
            RightFrozenWidth = regrownRight;
            UpdateColumnWindow(availableSize.Width);
            RelayRowsAndStripsIfWidthsMoved();
            desired = base.MeasureOverride(availableSize);
        }

        // A panel changed height: tell the stack for the next pass rather than measuring every open panel twice now.
        if (_detailsHeightChanged)
        {
            _detailsHeightChanged = false;
            (ItemsHostPanel as IMeasurableComponent)?.InvalidateMeasure();
        }

        return desired;
    }

    private double BesideRows()
    {
        var rail = GetTemplateChild("PART_SelectorRail") is
            MeasurableUIComponent { Visibility: Visibility.Visible } shown
            ? shown.Width
            : 0;
        return BorderThickness.Left + BorderThickness.Right + (double.IsNaN(rail) ? 0 : rail) + _barStrip;
    }

    protected internal override bool IsItemItsOwnContainer(object item) => false;

    protected internal override IUIComponent GetContainerForItem(object item) => new DataGridRow();

    protected internal override void PrepareContainer(IUIComponent container, object item)
    {
        if (container is not DataGridRow row) return;

        var flat = item as TreeRow;
        var index = flat != null && Rows != null ? Rows.IndexOf(flat) : -1;
        var band = AlternationCount > 0 && index >= 0 ? index % AlternationCount : 0;

        // Every row takes the row height - except a panel, which takes NO fixed height at all. A fixed one makes the
        // container a MEASURE BOUNDARY, and a boundary is exactly what a panel must not be: something changing inside it
        // (a tab switched to a taller one) would then never reach the row, the row would never re-measure, and the table
        // would go on reserving the height the panel used to want. Measured on the stand - the chart drew clipped.
        row.Height = flat?.Node is DataGridRowDetails ? Double.NaN : RowHeight;

        // The panels are NOT counted. A panel is the record above it said at length, so a number spent on one makes the
        // record after it look as though a row had gone missing - on the stand, opening the first record's panel
        // renumbered the second one 3.
        row.Attach(this, flat, band, index + 1 - DetailsRowsBefore(index));
    }

    protected internal override void ClearContainer(IUIComponent container)
    {
        if (container is DataGridRow row) row.Attach(this, null, 0);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new TreeDataGridAutomationPeer(this);
}
