### Changed

- The UI draws through the engine's own device types, not Vulkan's: its scissors and clips are `Rectangle<int>`, its
  viewports `Viewport<float>`, its blends `BlendEquation`s (`UIRenderComponent.ColorBlendEquation` too), and the
  drawing state it sets is the engine's `CompareFunction`, `CullMode`, `FillMode`, `ColorWriteMask` and
  `PrimitiveType`. A scissor is a value now, not three objects made each time one is cut. `WindowRendererBase.Viewport`
  and `Scissor` are of these types, and its unused `ClipRect` is gone.
- `IResourceFactory.CreateRenderTarget`, `RenderTargetImage` and `BitmapSource.Layout` take the engine's
  `TextureLayout`, not Vulkan's `ImageLayout`.
- `RuntimeStats.LastFenceWaitMs` holds how long the last window frame waited on its fence, from the window's device;
  the sandbox's diagnostics read it there and no longer name the engine's Vulkan device.
