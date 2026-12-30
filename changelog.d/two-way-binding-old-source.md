### Added

- `CanvasHistory.ForgottenSteps` counts the oldest steps gone, past its `Limit` or in a `Remap`: undone to the end, a
  drawing is then not as it was at first, and what tells unsaved changes by the history can tell.

### Fixed

- An element shown another object - its `DataContext` changed, or an object on its bindings' path replaced - no longer
  writes into the one it showed before. Its bindings move to the new object in turn: a new `Minimum` cut the value still
  shown, and the two-way binding wrote the cut value to the old object; a list given the new items let go of its
  selection and cleared the old object's.
- The star columns of a `TreeDataGrid` share the width its rows are seen in: its border and the column selector's rail
  were counted in, and a table of star columns scrolled sideways by as much.
- An ink stroke an element no longer draws leaves the screen whole: only its last point was taken off, and a wire of a
  `NodeGraph` let go over empty plane stayed there until something else redrew the view.
