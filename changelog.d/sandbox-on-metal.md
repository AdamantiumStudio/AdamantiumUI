### Added

- The sandbox draws with Vulkan or Metal on a Mac: its settings panel has the choice, taken from the next start. An
  application chooses for itself in `UIApplication.ConfigureGraphicsBackends`: `graphics.WithMetalBackend()` or
  `graphics.WithVulkanBackend()`.

### Changed

- The sandbox's gallery keeps its tabs on the left: the choice of their side is gone. Its Diagnostics switch stands in
  line with the fields next to it in every theme.

### Fixed

- Scrolling with the wheel or a trackpad moves the content with `UnlimitedUpdateRate` on: a glide and a flick took the
  short steps of such a loop for an edge and stopped at the first.
