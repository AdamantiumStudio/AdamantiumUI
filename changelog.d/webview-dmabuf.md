### Added

- `WebView` on Linux copies a page's frames from Chromium's own textures on the GPU, as on Windows: shared as DMA-BUFs,
  where the device imports them and Chromium draws on the same GPU (it is given the adapter's render node); elsewhere,
  and once a texture is refused, the frames still come as pixels in memory. `WebView.FramePath` tells which.

### Fixed

- `WebView` on Linux under Wayland drew its page at its size in the page's units on a screen of a scale: at 150% it
  filled two thirds of the view, the rest left blank. Chromium took the scale of its own window for the page's, and a
  page drawn off screen has no window; its fractional-scale support is turned off for the pages, which show none.
- A window resized while its content was not built anew yet crashed the process when a picture it showed - a tab's
  icon replaced by the page - had been let go meanwhile: the frame drawn again from the content before sampled the
  picture's freed texture. Such a picture is now left out of that frame.
