### Added

- **Cube transitions between contents.** `ContentTransition` gains `CubeLeft`, `CubeRight`, `CubeUp` and `CubeDown`.
  The old and the new content turn as two faces of a cube, joined at their edge, in perspective, wherever a content
  host takes a transition: `TabControl`, `ContentControl`, `ContentPresenter`. Each face animates one angle.
- `Transform.RotationCenterZ`: how deep the rotation center lies behind the element's plane. Turned about it, an
  element swings as a face of a box does.
