### Fixed

- A plate put back when the world's code is given again - the editor building the game's code - stands at its place
  under its entity again, where it was moved. Before, it stood at a place the world removed in its next update: the
  place was gone from the scene's hierarchy, though the plate still showed.

### Added

- The scene's controls can be looked into as a visual tree explorer looks into a window (`IControlsInspection`, a
  satellite of a universe given its UI): while it picks, the pointer over a plate frames the control under it and a
  press chooses it, the control itself never pressed; the one chosen stays framed in its plate while it picks, and
  is framed again once it picks again.
- `IUniverseUI.SourceThread`: where a binding on another thread - a window's inspector - writes the scene's controls.
- `ElementPropertiesBuilder` and `PropertyGrid.DefinitionBuilder`: an element inspected by its registered properties,
  grouped by the type that declares them, then what its data context holds.

### Changed

- `AdornerLayer.SetHover`, `SetSelection` and the hover and selection adorners take any element (`IUIComponent`).
