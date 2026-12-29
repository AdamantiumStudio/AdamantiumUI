### Added

- `ColorWheel`, and the square and the bars of `ColorPicker`, are stops for Tab, and the arrows move their markers: a
  hundredth of the surface a press, a tenth with Shift.
- `ZoomBox` takes the focus. `ZoomCommands` zoom the one that has it: Ctrl with plus and minus, Ctrl+0 to the content's
  own size, Ctrl+9 to the whole of it; the arrows move the view.
- A `TilesHost` is one stop for Tab: the arrows go from tile to tile, Space and Enter turn one over.
- The fields of a `StatusBar` that act are one stop for Tab, with the arrows between them and Enter for a press. A press
  leaves the focus where it was, in the text being written.
- `TextFillColorSuccess`, the color of a text on `SystemFillColorSuccessBackground`.

### Fixed

- The green of `AudioFormatBadges`, of a property grid's origin letter and of a data grid's success cells can be read in
  macOS light: it was too pale for a text.
- The times of a `StopwatchTimer`'s laps stand in straight columns, their figures of one width.
