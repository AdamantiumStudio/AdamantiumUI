### Added

- `CursorType.Grab` and `CursorType.Grabbing` (`Cursors.Grab`, `Cursors.Grabbing`): the open hand over what a press would
  drag, the closed hand carrying it. macOS shows its own hands, Wayland its cursor shapes; Windows has none, so they
  ship as `grab.cur` and `grabbing.cur` next to the drag cursors.
- `DragDrop.PressDrags`: whether a press on an element starts a drag - it is a source or inside one, on the source's grip
  when it has any, with nothing between that takes the focus.
- `UIComponent.ShownCursor`: the cursor shown over an element. Where it sets none of its own and a press would drag it,
  the open hand.
- Sandbox: a light's name dropped on a model's plate attaches the light to the model where it stands, so it moves with
  the model. While attached, the light's plate shows a Detach button that takes the light off where it stands.

### Changed

- `DragDrop`, `DragDropOptions` and `DragGhostAnchor` moved from `Adamantium.UI.Input` to `Adamantium.UI.Core.Input`,
  next to `IDragSession`. Code that names them needs `using Adamantium.UI.Core.Input;`; markup is unchanged.
- A table hooks its own row presses (`TreeDataGrid.CanUserDragRows`) and hands them to `DragDrop.PressRow`;
  `DragDrop.Start` is gone.
- Text that a press would drag selects nothing and shows the open hand instead of the I-beam.
- A press on a button or a field inside a drag source no longer drags the source: whatever takes the focus keeps its
  press (`DragDrop.PressTakenOnTheWay`).
- A move's drag feedback is the closed hand, not the four arrows; a grip (`DragHandle`) shows the open hand. A carried
  column header shows the closed hand too, as does a web page's own drag.
