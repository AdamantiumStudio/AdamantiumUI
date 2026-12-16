### Fixed

- On macOS a modal window is AppKit's modal one while it is modal (a modal session): it stays above the application's
  other windows - a press on its owner no longer shows the owner over it - and it is no child window of its owner, so
  it follows the mouse when dragged instead of trailing it in steps.
- On macOS a window placed between pixels - a centered dialog, the splash - took the size asked for while AppKit made
  it a point larger: its swapchain never caught up with its surface, and the loop ran without waiting while it was
  open.
