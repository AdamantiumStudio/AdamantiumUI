### Added

- **A screen of the world.** `UIRoot3D.WorldSize`: a plate as big as it says in metres (width, and height, 0 for its
  canvas's shape) stands in the world as a console's display does. It stands at its entity's point by its alignment
  (stretched, above it, as a plate stands), turned by `Rotation` in its entity's axes and with its entity. It is drawn as the scene is: in perspective, at its depth, and hidden
  by what stands before it. Its controls' canvas is its size in points, stretched over it, and pointing, typing and
  clipping work on it as on any plate. `ShowsThroughWalls` draws it at the nearest depth. The sandbox's light plate gains "A screen in the world".
