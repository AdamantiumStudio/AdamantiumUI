### Fixed

- macOS: a window torn out of a `DockingArea` shows the docking compass again while it is dragged by its caption, and
  docks where it is let go. The window server moved the window on its own and the area was never told; a window whose
  moves are followed (`IsMoveTracked`) is now carried by the application, raising `WindowMoving` and
  `WindowMoveCompleted`. The hidden automation window does the same.
- Automation: `Drop` keeps the pointer on its way across the desktop when the window it started in moves under it (a
  window carried by its caption); it used to go along with the window.
