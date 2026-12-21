### Changed

- The window renderer, the headless window renderer and the instanced fills ask the device instead of Vulkan:
  `SurfaceComposesWithAlpha`, `SupportsHeadlessPresenter` and `VideoMemorySize`. The window renderer no longer holds
  the window's surface itself.
