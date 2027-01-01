### Added

- Roots of the scene that overlap on the screen can gather into a stack (`UIRoot3D.CanStack`): the one of the highest
  `StackRank` is shown for all and knows the rest (`StackedRoots`). Only roots of one type gather; the width a root
  adds to tell their number (`UIRoot3D.StackMarkWidth`) does not count as overlapping.
- `UIRoot3DOptions`, a satellite of the universe: whether roots stack, whether a nearer one covers a farther, and
  whether one hides with what it marks (`UIRoot3D.IsCovered`).

### Fixed

- Of two roots seen through walls the farther could cover the nearer: they stand at one depth, and were drawn in no
  set order. The nearer covers now.
