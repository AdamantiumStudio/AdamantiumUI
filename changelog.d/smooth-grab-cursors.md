### Added

- `CursorType.DragMove` / `Cursors.DragMove`: drag feedback for a move, an arrow with a move badge, of one family with
  `DragCopy` and `DragLink`.

### Changed

- Nothing shows a hand when the pointer is only over something a press would drag (a source, a grip, a draggable row).
- A link drag shows `DragLink` instead of the pointing hand.
- The Windows drag cursors and hands are drawn in six sizes from 32 to 128 pixels, so Windows picks the one for the
  display's scale instead of stretching a 32-pixel picture; the hands are the size of the arrow.
