### Added

- `AllowDrag` and `DragData` on `InputUIComponent`, and `AllowDrop` on `FundamentalUIComponent`, which only stood unused
  before: the drag properties are the base's own, so a theme or a control below `Adamantium.UI` marks drag sources and
  drop targets too. `DragDrop.AllowDragProperty`, `DragDataProperty` and `AllowDropProperty` are the same properties,
  so markup that sets `DragDrop.AllowDrag` and the like works as before. `AllowDrop` is now off by default, as
  `DragDrop.AllowDrop` was.

### Changed

- **Breaking:** a `NodeGraph` node is added from the palette only by dragging its kind onto the plane, and it stands
  where it is let go; a click on a kind only selects it. `CanvasNodePalette.PickedKind` is gone. `NodeGraph.PickedKind`
  still puts a node down from code.
- **Breaking:** `ICanvasNodeKind.Icon` and `CanvasNode.Icon` are the keys of the marks among the resources - path data or
  a picture, as `IconPresenter` takes them - not the marks themselves. The palette's rows show each kind's mark.
