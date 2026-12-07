### Fixed

- macOS: a window's outline was cut at its corners, where the system rounds the window more than the theme's 10:
  the theme's `WindowCornerRadius` is now the radius macOS rounds windows with, taken from the first window and written
  again after each theme load, so windows, overlay windows, the color picker and a docked window's pane group follow
  it. The active window's outline is in the accent, as in the other themes.
