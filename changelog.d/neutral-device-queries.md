### Changed

- The window renderer, the headless window renderer and the instanced fills no longer name Vulkan types or extensions:
  they hold the window's surface with `HoldSurface` and ask `SurfaceComposesWithAlpha`, `SupportsHeadlessPresenter` and
  `GraphicsAdapter.VideoMemorySize`.

### Fixed

- The window renderer held the window's surface under the handle it read once and let go of it under the handle it read
  again: both are now the one handle of the parameters it holds the surface with.
