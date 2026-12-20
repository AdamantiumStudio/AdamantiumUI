### Changed

- The UI draws through the engine's own device types, not Vulkan's: its scissors and clips are `Rectangle<int>`, its
  viewports `Viewport<float>`, its blends `BlendEquation`s (`UIRenderComponent.ColorBlendEquation` too), and the
  drawing state it sets is the engine's `CompareFunction`, `CullMode`, `FillMode`, `ColorWriteMask` and
  `PrimitiveType`. A scissor is a value now, not three objects made each time one is cut. `WindowRendererBase.Viewport`
  and `Scissor` are of these types, and its unused `ClipRect` is gone.
- `IResourceFactory.CreateRenderTarget`, `RenderTargetImage` and `BitmapSource.Layout` take the engine's
  `TextureLayout`, not Vulkan's `ImageLayout`.
- The textures the UI makes - pictures, animated frames and their palette, texture arrays, the backdrop and group
  copies, the wallpaper, the halo fields - are described in the engine's own types: `TextureUsage`, `TextureLayout`,
  `TextureAspects` and `TextureTiling`, their kind from `Dimension` alone. A texture's tracked layout is
  `ITexture.Layout`.
- `RuntimeStats.LastFenceWaitMs` holds how long the last window frame waited on its fence, from the window's device;
  the sandbox's diagnostics read it there and no longer name the engine's Vulkan device.

### Fixed

- The sandbox views' release test waits for a picture still decoding in the background before it calls a view leaked;
  on a slow machine the large picture in the paragraph stand held its tree past the first collections.
