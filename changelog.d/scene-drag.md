### Added

- Drag and drop on the scene's plates. A drag started on a plate finds its target among the plates under the pointer,
  turned ones included. Its ghost is a picture of the dragged element, as a window's is, shown on a plate of its own
  that faces the camera at the nearest depth and is drawn over the other plates. Esc cancels the drag even when
  nothing on the plates has the focus.
- The scene takes its pictures with a `VisualRenderer` of its own, recorded and drawn in the scene's frames, not the
  application's.
- `IRootVisualComponent.KeepsDrags`, `DragGhost`, `Snapshots` and `RenderScale`: the root a drag starts in decides
  where the drag can go, what takes its ghost's picture and what shows it. A window's drag goes over the desktop with
  the application's renderer and the platform's ghost. The scene's overlay keeps its drags and shows their ghost itself.
- `IDragSession.IsDragging`.
- `VisualRenderer` is `IDisposable`: it lets go of its render device.

### Changed

- The scene's overlay gives its points as the camera's pixels, not as whole points.
- A snapshot is taken at its root's `RenderScale`; the root is found by `RootVisual`, so an overlay window's elements
  take their window's scale.
