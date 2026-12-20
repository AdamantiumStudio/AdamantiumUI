### Changed

- The UI draws into its textures through the engine device's high-level operations, with no command buffer or barrier
  of its own: layers, their bands, the squares of a layer drawn anew and the blur of a soft edge open and close with
  `BeginRendering(in RenderingDescription)` and `EndRendering()`, naming their target, how it begins, its clear color
  and the region of the window it holds; the backdrop's pyramid draws each level so, and the backdrop and a group's
  backdrop are copied with `CopyRegion`. The device gives back the viewports, scissors and target origin as each ends,
  so the UI no longer saves them. The window's frame is copied to the screen with the device's `BlitImage`.
- What runs before the window's pass is an `Action`, as the engine's `BeginDraw` takes it.
