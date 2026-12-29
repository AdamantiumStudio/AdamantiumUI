### Fixed

- Two fingers swiped across a trackpad over a `NumericUpDown` with Option (Alt) held scrub the number by how far they
  go: left lowers it, right raises it, as the left button's drag with Option does. Before, the swipe across was dropped
  and the fingers' small drift up and down stepped the number whichever way it happened to go.
