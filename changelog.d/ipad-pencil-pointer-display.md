### Added

- iPad: the Pencil held above the window is a pointer of its own, so what it is over answers before it touches, and
  fingers stop drawing on an `InfiniteCanvas`; a line drawn has every place the Pencil was measured at, not one a frame.
- iPad: the pointer of a mouse or a trackpad takes the look of the element's `Cursor`. iPadOS has a line for text and
  arrows of its own; the hands, the hourglass and the marks beside the arrow are drawn by the library.
- iPad: a window carried to another display is drawn at the pixels and the frames a second of that one.
- Sandbox: a page with every standard cursor; the page of ten fingers shows a pen above it and where it leans.

### Fixed

- A pen that left showed the mouse, standing still, the cursor of the window: it is that of what the mouse is over.
