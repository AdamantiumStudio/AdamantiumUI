### Fixed

- **A plate turned in depth is clicked where it shows.** A point on the screen was taken into an element by inverting
  its whole transform at the screen's depth. For a plate that does not face the camera, or any control turned with
  `RotationX`/`RotationY` and `Perspective`, that found the wrong control, and positions such as a slider's were off. The
  point is now found on the element's own plane along the line of sight. This covers hit testing, `GetPosition`,
  `TranslatePoint`, automation points and the automation's visible part of an element. Flat transforms find the same
  points as before.
