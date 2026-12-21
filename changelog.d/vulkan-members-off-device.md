### Changed

- The graphics tests make their main device through `IGraphicsDeviceFactory.CreateMainDevice` and hold it as the
  engine's neutral `IMainGraphicsDevice`.
- Panels take a shared surface's frames through `SharedSurface.CopyNewestFrame` and `FrameCopy`, the engine's new names
  of `LatchCopy` and `LatchedCopy`.
