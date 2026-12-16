### Changed

- A `PropertyGrid` builds its rows once for all the lines that change together, by the next layout: each line turned
  visible, given its "..." button or made read-only built them all again at once.

### Fixed

- A `PropertyGrid` line whose `IsReadOnly` changes while it is shown turns read-only, or editable again, at once: the
  row kept the state it was built with.
- A `PropertyGrid` line whose own property - `IsReadOnly`, `IsVisible` - is bound to the view model with a
  `FallbackValue` shows the view model's value: every build of the rows read the fallback.
- A `PropertyGrid` opens with the `NameColumnWidth` it is given: until its grip was dragged, the names stood 140 wide
  whatever the width.
- A plate of the scene stands at its entity after the world's code is built anew: it was put at the world's origin.
