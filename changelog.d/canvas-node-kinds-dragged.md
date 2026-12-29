### Changed

- **Breaking:** a `NodeGraph` node is added from the palette only by dragging its kind onto the plane, and it stands
  where it is let go; a click on a kind only selects it. The graph marks its plane a drop target itself, so a template
  of its own needs no `AllowDrop`. It answers only a drag over the plane itself: one over a target inside a node is left
  to that target, and anything that is not one of its kinds is refused but left unhandled.
- **Breaking:** `NodeGraph.PickedKind` and `CanvasNodePalette.PickedKind` are gone; `NodeGraph.Place(kind, at)` puts a
  node down from code - at the point, else where it was asked for, else in the middle of the view - and lands the wire
  that asked on it.
- **Breaking:** `ICanvasNodeKind.Icon` and `CanvasNode.Icon` are the keys of the marks among the resources - path data or
  a picture, as `IconPresenter` takes them - not the marks themselves. The palette's rows show each kind's mark; a
  section is drawn by its own template, and `CanvasNodeGroup.Icon` is gone.
