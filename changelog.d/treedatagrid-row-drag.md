### Added

- `TreeDataGrid.CanUserDragRows`: a row pressed and moved carries its record, or the records of all the selected rows
  when it is among them, as an `IReadOnlyList<object>`. A press on a row that is already selected changes the selection
  only when it is released, so that a drag carries the whole selection. Pressing and moving no longer sweeps a
  selection; Shift still extends it. A table that takes the drop (`DragDrop.AllowDrop`) shows a caret between its rows
  and gives its `DropCommand` the record of the row under the pointer (`DropTarget`) and the side, `Before` or `After`
  (`Placement`). Above the rows the drop goes before the first one shown, below them after the last; an empty table
  takes it with `InsertIndex` 0, as an empty list does. Any table can take rows from another this way, not only its
  own. Where the rows go is up to the application.
- `TreeDataGrid.SelectedItems`, as on `ListBox`: the records of the selected rows, in row order. It is settable and
  two-way: a view model's collection is kept up to date as the user selects, and changes the view model makes to it
  select those records' rows. A record the view model names before it has a row (the source still filling) stays in
  the collection and is selected when its row arrives, unless the selection has been changed some other way by then.
  With none set, the table makes its own the first time something reads it, so a selection nobody reads costs
  nothing.
