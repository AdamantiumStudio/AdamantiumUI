### Added

- Pictures of Y'CbCr in planes are drawn as the colors they hold. A shared surface of NV12 shown through
  `SharedSurfaceImage` is sampled as RGB through its conversion by the new `TexturedYCbCr` pass of `UIBasicEffect`
  (a `Sampler2D`). It is sampled linearly where the GPU filters that format so, whatever the image's `Sampling` asks.

### Changed

- A brush whose picture is of Y'CbCr in planes draws nothing. A brush's draws have no sampler of that picture's
  conversion.
