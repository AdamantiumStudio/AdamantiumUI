### Added

- `WebView` on Linux copies a page's frames from Chromium's own textures on the GPU, as on Windows: shared as DMA-BUFs,
  where the device imports them and Chromium draws on the same GPU (it is given the adapter's render node); elsewhere,
  and once a texture is refused, the frames still come as pixels in memory. `WebView.FramePath` tells which.
