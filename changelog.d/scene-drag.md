### Added

- Drag and drop on the scene's plates. A drag started on a plate finds its target among the plates under the pointer,
  turned ones included. Its ghost is a plate of its own, facing the camera at the nearest depth and drawn over the
  other plates, showing the dragged element live. Esc cancels the drag even when nothing on the plates has the focus.
- `IRootVisualComponent.KeepsDrags`, `DragGhost`, `ShowDragGhost` and `HideDragGhost`: the root a drag starts in
  decides where the drag can go and who shows its ghost. A window's drag goes over the desktop with the platform's
  ghost. The scene's overlay keeps its drags and draws their ghost itself.
- `IDragSession.IsDragging`.

### Changed

- The drag's ghost snapshot renderer now comes from the source's UI context.
