### Added

- `NodeGraph`: a node kind can carry an icon (`ICanvasNodeKind.Icon`). The node header and the palette show it before
  the title.
- `NodeGraph`: a socket kind says how its sockets and wires look. `ICanvasSocketKind.Shape` picks a circle, diamond
  or square socket. `WireThickness` sets how thick its wires are, and `WireDash` makes them solid, dashed or dotted.
  The wire being dragged out of a socket looks the same.
- `NodeGraph`: a socket can stand against a row of a node's content. Mark the row's element with
  `CanvasNode.InputSocket="Name"` or `CanvasNode.OutputSocket="Name"` and the pin of that name sits at the node's edge,
  level with that row. It is no longer listed in the pin column.
- `NodeGraph.Frames` and `NodeGraph.FrameKinds`: comment frames as the application's own objects (`ICanvasFrame`,
  `ICanvasFrameKind`). A frame model and the frame drawn on the plane follow each other both ways. A frame drawn round
  the selection, or read back from a file, joins the collection, and undo and redo keep it in step.
  `NodeGraph.NodesIn(frame)` tells which nodes stand inside a frame. `FrameSelection` takes the kind of frame to draw.

### Changed

- `NodeGraph`: kind colors are brushes, so a kind can be a gradient. This covers `ICanvasNodeKind.Accent`,
  `ICanvasSocketKind.Color` and `ICanvasFrameKind.Color`. A node or frame with no color of its own wears a copy of its
  kind's brush, and again when its own color is cleared. A wire is drawn in a single color: the first stop of a
  gradient. A node's or frame's own `Accent` stays a single color.

### Fixed

- `NodeGraph`: a node deleted on the plane stayed in the application's `Nodes`. It now leaves the collection, and undo
  brings it back together with its wires.
