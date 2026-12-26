### Fixed

- `InfiniteCanvas.Selection` set by the application left the canvas's commands (`AlignCommand`, `GroupCommand`...) as
  they were asked before, a button bound to one gray, and the frame's place and automation unaware of it.
- `CanvasHistory` says when `NextUndo` and `NextRedo` change, as it did of `CanUndo` and `CanRedo`.
- The bar over a selection is there in the design mode alone, as the frame round it: it stayed over a plane whose
  controls are used, where nothing is edited.
- Ink and arrows drawn many at once, such as the wires of a large `NodeGraph` as it opens, are all in the first frame
  shown: those the buffer had no room for were left out until something else was drawn again.
- `TreeDataGrid.RowHeight` changed while the table is shown is the height of the rows in sight too, not only of those that
  come into sight later.
- `TreeDataGrid` in the dark variant of Fluent: the lines between cells were of nearly the color of a shaded row.
