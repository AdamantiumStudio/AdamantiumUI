### Changed

- `TreeDataGrid.CanUserDeleteRows` and `CanUserAddRows` are off by default. A table shows records; deleting rows with
  `Delete`, adding them with `Insert`, and `ShowNewItemRow`'s blank row are now choices an application turns on. The blank
  row stands only where `CanUserAddRows` is on as well. `DeleteSelectedRows` and `AddRow` follow the flags, as the keys
  do, so a table that relied on the old defaults - or calls them from its own buttons - sets both to `True`.
