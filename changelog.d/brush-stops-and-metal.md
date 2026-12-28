### Fixed

- A `{Binding}` on a `GradientStop` reads the data of the element drawn with the brush, as one on the brush itself does.
  It found no data before, and the gradient was drawn as nothing.
- `MaterialBrush` with `Material="Metal"` had black streaks where its face was flat; so could varnished wood.
