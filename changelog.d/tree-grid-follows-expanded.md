### Changed

- `TreeDataGrid` follows the member `IsExpandedPath` names on a record that tells its changes: one the application opens
  or shuts opens or shuts its row, as `TreeView` does. It was read only as the rows were built.
- `TreeDataGrid.SelectedItem` is a record. Set from code or a binding, it selects the record's row and brings it into
  view; null, or a record with no row, selects nothing. `SelectedIndex` set selects that row. A row selected by the
  pointer or the keyboard writes its record back, with `SelectedIndex` and `SelectionChanged`; a selection emptied
  writes nothing back. `SelectedItem` and `SelectedIndex` were not tied to the grid's selection before.

### Fixed

- `TreeDataGrid`: the cells of rows deleted by Delete stayed drawn as selected.
