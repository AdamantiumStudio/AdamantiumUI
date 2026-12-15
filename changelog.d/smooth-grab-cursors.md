### Added

- `CursorType.DragMove` / `Cursors.DragMove`: drag feedback for a move, an arrow with a move badge, of one family with
  `DragCopy` and `DragLink`.
- A universe's output carries the drag cursors (`OutputCursor.DragMove`, `DragCopy`, `DragLink`): a drag over a 3D
  scene's controls shows what a drop would do, as a window does, instead of the arrow.

### Changed

- Nothing shows a hand when the pointer is only over something a press would drag (a source, a grip, a draggable row).
- A link drag shows `DragLink` instead of the pointing hand.
- The Windows drag cursors and hands are drawn in six sizes from 32 to 128 pixels, so Windows picks the one for the
  display's scale instead of stretching a 32-pixel picture; the hands are the size of the arrow.

### Fixed

- A centered element measured with no bound on its width is cut to its slot again: since a centered element wider
  than its slot kept its own width, a tile's name in a list of tiles of a set size - measured unbounded - ran over the
  tiles beside it instead of trimming or wrapping. Only an element measured against a bounded width, and wider still,
  stands out of its slot on both sides.
