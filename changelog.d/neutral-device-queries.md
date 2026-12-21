### Changed

- The window renderer and the instanced fills ask the device instead of Vulkan: `SurfaceComposesWithAlpha` and
  `VideoMemorySize`. The window renderer no longer holds the window's surface itself.
- Presenters are made by `IGraphicsDevice.CreatePresenter`. The headless window renderer asks for a headless one and
  gets what the device can do: a window-less swapchain, or a render target.
