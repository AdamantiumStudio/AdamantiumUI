### Fixed

- Windows: the context menu of a `RenderTargetPanel` that turns its camera while the right button is held opened in the
  middle of the window, not where it was clicked. While the cursor is hidden for mouse look, a button or the wheel now
  comes from where the cursor vanished, not from the point it is pinned to.
- The cursor no longer blinks on a right click in a `RenderTargetPanel` with `MouseLookMode.Drag`: it is hidden once the
  mouse has moved past the drag threshold, not at the press. A hand shaking on a click no longer turns the camera.
