### Added

- `IUIComponent.ShownCursor` (was protected internal on `UIComponent`) and `CursorState.AskedBy`, the element whose cursor
  is shown.
- `CursorState.ShowAgain` and `DragDrop.PressChanged`: the cursor under a pointer that stands still is shown again when a
  source or a grip comes or goes.

### Fixed

- The cursor changes under a still pointer when `DragDrop.AllowDrag`, `DragDrop.IsDragHandle` or `DragHandle.IsActive`
  changes.
- Text no longer works out on every pointer move whether a press would drag it. Finding a source's grips takes one walk,
  not a nested iterator per element.
- A context whose services have no drag ghost window, as in a test harness, drags without one again instead of
  throwing "IDragGhost is not registered".
