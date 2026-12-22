### Added

- The sandbox draws with Metal on a Mac when `ADAM_GRAPHICS=metal` is set. An application chooses for itself in
  `UIApplication.ConfigureGraphicsBackends`: `graphics.WithMetalBackend()` or `graphics.WithVulkanBackend()`.

### Fixed

- Scrolling with the wheel or a trackpad moves the content with `UnlimitedUpdateRate` on: a glide and a flick took the
  short steps of such a loop for an edge and stopped at the first.
