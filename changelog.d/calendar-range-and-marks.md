### Added

- `Calendar.SelectedRange`: the run of days selected, first to last, bound both ways. One that cannot be selected is
  refused, as a day is by `SelectedDate`.
- `GridSplitter` is moved by the keyboard: Tab reaches it, the arrows along its way move it by `KeyboardIncrement`. A
  drag still leaves the focus where it was.

### Fixed

- A style around a `Calendar` reaches its days, months and years, as it reaches a list's rows: the days of a mark can be
  styled by its classes from a page (`CalendarDayButton.Holiday`), not from the application alone.
- `ColorPicker`: the markers of the square and the bars are whole at the ends in every theme; they were cut in half.
