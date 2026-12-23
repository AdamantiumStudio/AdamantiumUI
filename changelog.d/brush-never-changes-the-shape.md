### Fixed

- A border in a gradient, a pattern, noise, a picture, a fractal or a material was drawn as a mesh of its own: jagged on
  round corners, and left as it was when its thickness changed. A brush now only colors a rectangle, an ellipse or a
  regular polygon: its fill, border and pen take one shape from one distance field, whatever they are painted with.
- A solid border round a card filled with a gradient, a pattern, noise or a fractal was not drawn at all, nor one of
  unequal sides round a material.
- A ring filled with a gradient, a pattern, noise, a picture or a material was drawn as the whole ellipse, and so was a
  part of an ellipse in a material.
- A fractal fills any shape, not a rectangle alone, and a pen in one shows it along any line instead of its two colors
  mixed into one.
- A regular polygon in a material stood at the wrong angle and lost its ring.
- The ground showed faintly through where a border meets its fill along a round corner.
- An outline over a fill in a gradient or a pattern ignored the pen's `MinimumDeviceThickness` and `FitDashesToContour`.
- A turned rectangle, ellipse or regular polygon in an element drawn as a raster lost its outline.
