### Fixed

- A `{Binding}` on a `GradientStop` reads the data of the element drawn with the brush, as one on the brush itself does.
  It found no data before, and the gradient was drawn as nothing. A stop added later, and one of a brush inside a drawing,
  read it too.
- `GradientStops.Clear()` lets go of the stops: a change of one taken out so still redrew the brush.
- `MaterialBrush` with `Material="Metal"` had black streaks where its face was flat; so could varnished wood.
