### Added

- **Cube transitions between contents.** `ContentTransition` gains `CubeLeft`, `CubeRight`, `CubeUp` and `CubeDown`.
  The old and the new content turn as two faces of a cube, joined at their edge, in perspective, wherever a content
  host takes a transition: `TabControl`, `ContentControl`, `ContentPresenter`. Each face animates one angle.
- `Transform.RotationCenterZ`: how deep the rotation center lies behind the element's plane. Turned about it, an
  element swings as a face of a box does.

### Changed

- A content transition's duration (`TransitionDuration`, `TabControl.ContentTransitionDuration`) is NaN by default: the
  transition's own length, a quarter of a second for a slide and 0.6 s for a cube's turn. A duration set is kept.
- Content built in the background (`DeferContent`) has its loading visual come in with the swap, in the place of the tab
  being entered, a cube's second face, instead of after it. The content takes its place once the swap is over.

### Fixed

- A page that slid out was held off to the side when the slide ended. Kept alive and brought in again by a transition
  along another axis, such as a cube or a slide up, it came in from where the last slide had left it. A slide now lets
  each page's move go once it is over, as a cube's turn does.
