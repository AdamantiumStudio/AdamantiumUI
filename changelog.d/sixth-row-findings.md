### Added

- `TilesHost.RowCount` and `ColumnCount`: the shape the board has, counted from its tiles where only one side is given.

### Changed

- Until its `PageSize` is set, a `DataPager` takes the page size of its source instead of giving it 25, and its picker
  shows a size that is not among `PageSizes`.
- A binding's `StringFormat` writes into a property of type object, a button's `Content`, as into one of text.

### Fixed

- A `TilesHost` with only `Columns` or only `Rows` set shows its tiles; it was empty.
- The figures of a digital `Clock`, `CountdownTimer` and `StopwatchTimer` stand in the middle of the room given, their
  cards no higher than the figures.
- A status bar's field that shrinks trims its text; it ran over the next field.
- A disabled accent button's outline goes out with its fill in Fluent and macOS; it read as the ring of the focus.
- The arrow of a toolbar's overflow button is seen while its menu is open in Fluent and macOS.
- A vertical `ToolBarTray` in Graphite has its line at its side, not under it.
- `AudioFormatBadges` in a column has the rate and the bitrate in the middle of their marks, as the others.
