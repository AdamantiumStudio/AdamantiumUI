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

- `NodeGraph`: graph colors are `CanvasPaint` values, so a color can be a gradient. A `CanvasPaint` holds one or more
  color stops and an angle. It is a plain value, not a brush, so it can live in a model and be saved to a file. A
  `Color` converts to a one-stop paint, so `Accent = Colors.Red` still works. This covers `ICanvasNode.Accent`,
  `ICanvasFrame.Accent`, `ICanvasNodeKind.Accent`, `ICanvasSocketKind.Color` and `ICanvasFrameKind.Color`. The graph
  makes a brush from the paint for each thing it draws. A node or frame with no paint of its own wears its kind's
  paint. A wire is drawn in one color: the paint's first. The inspector's color line for a node shows the first color,
  and a color picked there becomes a one-stop paint.

### Fixed

- `NodeGraph`: a node deleted on the plane stayed in the application's `Nodes`. It now leaves the collection, and undo
  brings it back together with its wires.
- A language or appearance change could fail with a `NullReferenceException` when it reached a UI context that was
  already gone but not yet finalized. Contexts that are no longer in use are now skipped.
- `ToolTipService`: the wait before a tooltip ran on the thread that first showed any tooltip. When that thread had no
  UI loop, it ran on a timer thread instead, so the tooltip could open while the UI thread was walking the tree. The
  wait now runs on the loop of the element the tooltip belongs to.
