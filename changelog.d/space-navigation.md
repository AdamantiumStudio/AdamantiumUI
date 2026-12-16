### Added

- A map entry of scene roots can name its kind (`UIRoot3DMapEntry.Kind`), and the kinds the universe's libraries
  bring are listed (`UIRoot3DKinds`), so a host can switch each kind of root on or off.
- A root on an entity knows how far the camera is (`CameraDistance`) and how many points a meter takes there
  (`PointsPerMeter`), for markup that fades or shows a distance.

### Fixed

- Drawing the scene's roots leaves the device's topology and primitive restart as it found them.
