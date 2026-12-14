### Added

- `ICanvasNode.Copy()`: the application's copy of its node. Copying, pasting and duplicating a `NodeGraph` node that
  stands for the application's node puts down that node's copy, and the copy joins the graph's `Nodes`, wired as the
  originals were between them. Undo takes it out again.

### Fixed

- Duplicating or pasting a node of a `NodeGraph` bound to `Nodes` put down a bare strip that the graph did not hold:
  it was not saved and did not run. A node whose `Copy()` gives nothing (the default) is now left out of the copy.
- A `NodeGraph` node inside a group, put back by an undo, stood on the plane twice: in its group and on its own.
