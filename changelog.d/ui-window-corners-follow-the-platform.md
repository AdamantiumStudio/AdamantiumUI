### Fixed

- Fluent and Graphite windows are rounded as the platform rounds them: on macOS their outline followed square corners
  the system cut off. `WindowCornerRadius` is in both themes' metrics (0, square, where the platform writes none), and
  the window's outline takes it; square over the whole screen and under the system's own frame.
