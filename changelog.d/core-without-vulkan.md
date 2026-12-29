### Changed

- `Adamantium.UI` no longer references Vulkan itself: the texture limits come from the engine's neutral
  `GraphicsAdapter`, and the Vulkan back end comes through the engine.
- `UIApplication.CreateGraphicsSettings` gives the engine's neutral settings. What an application asks of Vulkan itself -
  extensions and layers - goes to `WithVulkanBackend(vulkan => ...)` in `ConfigureGraphicsBackends`.
