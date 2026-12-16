### Fixed

- A plate put back when the world's code is given again - the editor building the game's code - stands at its place
  under its entity again, where it was moved. Before, it stood at a place the world removed in its next update: the
  place was gone from the scene's hierarchy, though the plate still showed.

### Added

- The scene's controls can be looked into as a visual tree explorer looks into a window (`IControlsInspection`, a
  satellite of a universe given its UI): while it picks, the pointer over a plate frames the control under it and a
  press chooses it, the control itself never pressed. The one chosen - by a press or by a tree of the controls - is
  framed in its plate; picking stopped takes the frames down and keeps the choice.
- `IUniverseUI.SourceThread`: where a binding on another thread - a window's inspector - writes the scene's controls.
- `ElementPropertiesBuilder` and `PropertyGrid.DefinitionBuilder`: an element inspected by the registered properties
  given a value, grouped by the type that declares them, those at their default in one closed group, then what its data
  context holds; an object value is one line, never opened.

### Changed

- `AdornerLayer.SetHover`, `SetSelection` and the hover and selection adorners take any element (`IUIComponent`).

### Fixed

- An inspector row showing an element the object holds - a border's child, a content control's content - no longer takes
  it out of its tree: the row shows the element's type name, and the element stays where it was.
