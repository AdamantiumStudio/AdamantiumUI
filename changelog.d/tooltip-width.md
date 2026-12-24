### Added

- A tooltip's text goes on in a new line once its card is as wide as the theme allows (`ToolTipMaxWidth`, 320), and
  `ToolTipService.MaxWidth` sets another width, for one element or, inherited, for all inside a window or a panel. A
  tooltip made of elements is as wide as it asks to be, until that is set on its own element.
- `RingProgressBar.Diameter`: the size of a ring with no `Width` and no `Height`, given by the theme.

### Fixed

- `WrapPanel` as an items panel with `IsVirtualizing="False"` put its items in cells of one size all the same: each has
  its own size now, with `ItemSpacing` and `WrapSpacing` between them.
- A `Badge` in a row of a list, or anywhere a text color is handed down, drew its number in that color instead of its own.
- A `RingProgressBar` could not be made smaller than its theme's size: its rings ran over the row they were in.
- A press on a `Badge` goes to the button under it: laid over the button's corner, the badge took it.
- A collapsed child of a `UniformGrid` took a cell, and left a hole in the grid.
- How far a `Separator` stops short of its edges was fixed in its template: it is its `Padding` now, and zero takes the
  rule from edge to edge.
