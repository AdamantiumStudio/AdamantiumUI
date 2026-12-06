### Fixed

- `Path`, `Polygon` and `Line` ignored `Stretch`: they drew their geometry at its own coordinates and size whatever it
  said. They now fit it to their size as WPF does - the geometry's bounds scaled, `Uniform` alike both ways,
  `UniformToFill` alike and cut off at the shape's edge, `Fill` each way apart -, from the top-left, the stroke not
  scaled and kept inside. The geometry given is not changed, so one geometry may be shared by shapes of several sizes;
  it fills as it did unstretched, and a `MeshGeometry` keeps its triangles. A frozen `MeshGeometry`, which has let go
  of its points, is placed by the fit instead, its pen scaled with it. As in WPF, a miter's point or a square cap may
  reach past the room kept for half the stroke. An icon that set `Stretch` and was drawn at its own coordinates draws
  differently now; drop its `Stretch` to keep it as it was.
- A shape kept the size of its old stroke when its stroke was shown or hidden, or its thickness, joins or caps
  changed: they now lay it out again. Another brush of a shown stroke - a color animated - only redraws it.
- `GeometryGroup.Bounds`, `StreamGeometry.Bounds`, `PathGeometry.Bounds` and `LineGeometry.Bounds` left out the
  geometry's own `Transform`, which it is drawn under: a `Path` whose data had one was sized by its untransformed
  outline.
- The audio player's icons no longer set a `Stretch` they never had: they look as before.
