### Changed

- `TreeDataGrid.CanUserDeleteRows` and `CanUserAddRows` are off by default. A table shows records; deleting rows with
  `Delete` and adding them with `Insert` are now choices an application turns on. `DeleteSelectedRows` and `AddRow`
  follow the flags, as the keys do, so a table that relied on the old defaults - or calls them from its own buttons -
  sets both to `True`.
- `TreeDataGrid.ShowNewItemRow` is now `ShowEmptyRow`, and `NewRowHint` is `EmptyRowHint`. The row under the records is
  always empty, a placeholder. A new record can be typed into it, and its hint shows, only where `CanUserAddRows` is
  on. The theme part is `PART_EmptyRow` (a `DataGridEmptyRowPresenter`) inside `PART_EmptyRowBand`.

### Fixed

- The empty row of a `TreeDataGrid` follows a change of `EmptyRowHint` after layout, such as a language switch, instead
  of keeping the old hint.
