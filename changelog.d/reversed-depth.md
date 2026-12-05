### Changed

- The union of overlapping strokes and coloured meshes clears its scratch depth to the UI's own farthest, 1, as the
  engine's `ClearDepthInRect` now clears to 0 by default, its depth being reversed.
