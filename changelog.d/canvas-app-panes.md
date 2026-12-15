### Added

- `InfiniteCanvas.AppPanes`: the application's own `CanvasPane`s, placed by the canvas with its own and kept clear of
  them. A pane in a corner stacks with whatever else is in that corner, in the order of the collection. A pane
  without a name keeps the `Placement` it is given; a named one has its place remembered with the layout.
- `CanvasPaneKind.Plain`: a pane that is its content alone, with no plate, shadow or handles - for something that
  brings its own look, such as an `InfoBar`.

### Changed

- A pane in a bottom corner stands on top of the view bar when it is too wide to stand beside it, instead of lying
  over it. The pane in the top corner above it is given only the room left above it.

### Fixed

- A pane moved from following the selection to a corner while nothing was selected stayed hidden.
- The canvas placed its panes in the order they arrived, not the order they stand in, so a pane inserted before
  another was stacked after it.
