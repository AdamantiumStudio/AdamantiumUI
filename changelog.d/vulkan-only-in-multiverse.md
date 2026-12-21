### Changed

- Nothing in Adamantium.UI and Adamantium.UI.WebView names the engine's Vulkan back end: the device factory comes from
  `GraphicsBackend` (Adamantium.Multiverse), shaders compile through `IGraphicsDevice.EnsureShadersCompiled()`, and
  shared surfaces are the engine's neutral `Adamantium.Graphics.SharedSurface`.
