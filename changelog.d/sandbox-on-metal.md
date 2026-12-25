### Added

- The sandbox draws with Vulkan or Metal on a Mac: its settings panel switches between them at once, and the next start
  keeps the choice. An application chooses what it starts with in `UIApplication.ConfigureGraphicsBackends`:
  `graphics.WithMetalBackend()`, `graphics.WithVulkanBackend()` or `graphics.WithBackend(kind)` for a setting, and
  changes it while it runs by setting `IGraphicsDeviceService.GraphicsDeviceFactory`.

### Changed

- The sandbox's gallery keeps its tabs on the left: the choice of their side is gone. Its Diagnostics switch stands in
  line with the fields next to it in every theme.

### Fixed

- Scrolling with the wheel or a trackpad moves the content with `UnlimitedUpdateRate` on: a glide and a flick took the
  short steps of such a loop for an edge and stopped at the first.
- The devices made again while the application runs - after the graphics card is lost, or the debug mode is switched -
  no longer take a part of the picture with them. Pages kept while they are away (`x:KeepAlive`), open popups and slide
  panels, adorners and the scene's plates are drawn again, pictures of controls taken off screen are made on the new
  device, and animated pictures are built for it anew.
