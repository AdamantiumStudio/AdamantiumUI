### Changed

- `InfiniteCanvas` is what one draws on: the pen, shapes, curves, text, textures and the erasers work on it, and
  `Ink`, `InkThickness`, `ShapeFill`, `TextSize`, `EraserSize`, `Objects`, `ObjectTemplateSelector`, `ExportSvgCommand`,
  `ImportSvgCommand` and `SvgRead` are its own. Its inspector has the switch of snapping to the grid.
- `NodeGraph` is still an `InfiniteCanvas` with nothing drawn on it: its `IsDrawing` is false.

### Fixed

- `InfiniteCanvas.Selection` set by the application left the canvas's commands (`AlignCommand`, `GroupCommand`...) as
  they were asked before, a button bound to one gray, and the frame's place and automation unaware of it.

### Removed

- `DrawingBoard`: it is `InfiniteCanvas` now, with the same members.
