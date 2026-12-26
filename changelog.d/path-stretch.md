### Added

- `MatrixTransform`: a transform given as its matrix, for one that no scale, rotation, skew and move put together in
  their fixed order - a geometry's own transform followed by a stretch, say. Its values, set, apply after the matrix;
  `TransformValues.Matrix` carries it, so it works as a render transform and in a `TextEffect` too.
- `Clone()` of `StreamGeometry`, `PathGeometry`, `GeometryGroup`, `CombinedGeometry`, `LineGeometry` and
  `EllipseGeometry`, which threw or returned null, and `Clone()` of every path segment and of `PathFigure`.

### Changed

- `Geometry.Clone()` gives a geometry of its own drawn as the original is now: what it is made of copied - figures,
  segments, points, children -, `IsClosed`, and its `Transform` as a `MatrixTransform` of its own, so nothing of the
  clone changes with the original. A geometry of one's own implements `CloneCore()` for what it is made of. Clones
  shared the original's transform, and those of `RectangleGeometry` and `RegularPolygonGeometry` dropped it.
- `PathSegment.Clone()` is abstract: a segment of one's own implements it.

### Fixed

- An `EllipseGeometry` whose `Transform` changed after it was drawn was drawn again from where the old transform had
  put it, the new one on top; a `LineGeometry`, as one more line beside the old.

- `Path`, `Polygon` and `Line` ignored `Stretch`: they drew their geometry at its own coordinates and size whatever it
  said. They now fit it to their size as WPF does - the geometry's bounds scaled, `Uniform` alike both ways,
  `UniformToFill` alike and cut off at the shape's edge, `Fill` each way apart -, from the top-left, the stroke not
  scaled and staying inside. As in WPF, the shape draws a clone of its geometry, made again when the geometry changes,
  under the geometry's own transform and then the fit; the geometry given is not changed, so one geometry may be shared
  by shapes of several sizes. It fills as it did unstretched, and a `MeshGeometry` keeps its triangles. A frozen `MeshGeometry`, which has let go
  of its points, is placed by the fit instead, its pen scaled with it. As in WPF, a miter's point or a square cap may
  reach past the room left for half the stroke. An icon that set `Stretch` and was drawn at its own coordinates draws
  differently now; drop its `Stretch` to keep it as it was.
- A shape stayed at the size of its old stroke when its stroke was shown or hidden, or its thickness, joins or caps
  changed: they now lay it out again. Another brush of a shown stroke - a color animated - only redraws it.
- `GeometryGroup.Bounds`, `StreamGeometry.Bounds`, `PathGeometry.Bounds` and `LineGeometry.Bounds` left out the
  geometry's own `Transform`, which it is drawn under: a `Path` whose data had one was sized by its untransformed
  outline.
- The audio player's icons no longer set a `Stretch` they never had: they look as before.
