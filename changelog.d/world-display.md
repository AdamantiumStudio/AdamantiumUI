### Added

- **A screen of the world.** `UIRoot3D.WorldSize`: a plate as big as it says in metres (width, and height, 0 for its
  canvas's shape) stands in the world as a console's display does. It stands at its entity's point by its alignment
  (stretched, above it, as a plate stands). Size and facing are apart: `FacesCamera` (the default) lays it in the screen's
  plane, a sign in the world facing the player; set false, it is turned with its entity, as a console's display is. It is drawn as the scene is: in perspective, at its depth, and hidden
  by what stands before it. Its controls' canvas is its size in points, stretched over it, and pointing, typing and
  clipping work on it as on any plate. `ShowsThroughWalls` draws it at the nearest depth. The sandbox's light plate gains "A screen in the world".

### Changed

- A plate that does not face the camera turns with its entity: `UIRoot3D.Rotation` is in its entity's own axes, then
  its entity's turn. Before, it was in the world's axes and left the entity's turn out. A turned plate on a turned
  entity stands differently.
