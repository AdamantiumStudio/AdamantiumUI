### Changed

- `AudioPlayer`'s bar for a station is a `PatternBrush` of 10 px stripes in the theme's accent and its darker step,
  drawn as one pattern at any length and scale, instead of a tiled `DrawingBrush` baked to a texture. It looks the
  same on screen, and follows the accent as before; printed, it is a picture rather than vector tiles.

### Fixed

- A print, or a PDF, left out a fill the GPU draws and a print has no vector for - a `PatternBrush`, `NoiseBrush`,
  `FractalBrush`, `ConicGradientBrush`, `MeshGradientBrush`: the element was taken for vector and its fill dropped.
  Such an element now has its own drawing printed as a picture, as one showing a live surface has; what it holds stays
  vector.
