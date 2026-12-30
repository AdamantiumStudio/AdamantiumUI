### Fixed

- A processor attached to an open window's `WindowRenderService`, or detached from it, could lose a frame: it now joins
  and leaves on the UI thread, before the window's next update and while the render thread draws nothing.
