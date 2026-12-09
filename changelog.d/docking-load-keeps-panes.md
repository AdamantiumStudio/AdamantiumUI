### Added

- `DockingWorkspace.Load(state, keepPane)` loads a saved layout with only the panes `keepPane` accepts: one left out is
  neither made again nor placed. A document that could not be opened again is left out this way, instead of coming back
  as a blank instance made from its type. `DockingLayoutSerializer.KeepPanes` takes the panes out of the saved text - its
  tree, edge bars, tables and active pane - and moves a group's active tab down past those taken out ahead of it.
- `DockingWorkspace.WindowClosing` (and `DockingArea.WindowClosing`): raised as the window the area is in closes, once
  what was not saved is answered for, while the arrangement is still whole - the moment to save it. Not raised when the
  answer cancels the closing.
