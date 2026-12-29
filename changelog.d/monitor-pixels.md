### Added

- `ScreenInfo.PixelRatio`, `IWindow.DisplayPixelRatio` and `DisplayPixelRatioChanged`: how many pixels of the monitor
  itself show one that a window draws. Below 1 where the desktop is drawn larger than the monitor and shrunk to it, as
  macOS does in its scaled modes.
- `RenderTargetPanel.ResolutionScale`: how many pixels the universe in a panel is drawn with for each of the monitor's,
  above 1 for a cleaner picture, below 1 for a cheaper frame; never more than the device's largest texture holds.
- `HUDProcessor` shows the HUD of what the player is in charge of, under the scene's or the game's own: the one it
  names of the game's code, else the one it comes with. It changes as they take over another.
- The designer's host tells which elements of a file can be dragged - those a grid or a canvas holds - and how each is
  placed ("movables"), and draws a root with no size of its own over the whole design size ("fill").
- On a Mac the paddles of an Xbox Elite Series 2 that GameController says nothing of are read from the gamepad itself,
  once Input Monitoring is allowed.
- `UniverseKeys` is public: the engine's key for a key of the interface.

### Changed

- A universe shown in a panel is drawn in the monitor's own pixels. On a 4K monitor that macOS runs as 2560×1440 a scene
  took 1.8 times the pixels the monitor could show.

### Fixed

- The designer's host said the size of an element under a `Viewbox` as it was before that scaled it.
- The outline of a shape was drawn over a later shape lying on it.
