### Added

- The sandbox draws with Metal on a Mac when `ADAM_GRAPHICS=metal` is set. An application chooses for itself in
  `UIApplication.ConfigureGraphicsBackends`: `graphics.WithMetalBackend()` or `graphics.WithVulkanBackend()`.
