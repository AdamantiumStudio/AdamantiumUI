### Added

- A list on a scene plate shows where a drop would land. The plate (`UIRoot3D`) is an `IAdornerHost` with its own
  `AdornerLayer`; the line is drawn in its plane, over its controls and under its popups, as a window draws it.
- `IAdornerHost.TryFind` finds the host that draws an element's decorations: the nearest above it, or the one an open
  popup is shown by.

### Fixed

- An adorner takes the theme of what it decorates, not the application's: a scene plate's, the scene's own.
