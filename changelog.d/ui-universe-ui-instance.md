### Changed

- A universe's scene controls live in its own instance of the UI, `IUniverseUI` (`UniverseUI` by default, open to be
  extended), which the universe is given as it is made: `universe.WithUI()`, `.WithUI<MyUniverseUI>()` or
  `.WithUI(instance)`. `UniverseUIService` runs it by the universe's frames - begun after the universe's update and ended
  once every output was drawn, once a frame however many outputs it has - and the `ControlProcessor` takes it as it is
  attached and lays out, records and draws its overlay in it, on the universe's thread. The editor's loop no longer lays
  the plates out from what the universe's thread saw of the scene. A universe made without one draws no plates.
- The instance's themes and resources are its own: it starts on the theme the process's application wears, or the
  platform's in a game's process, and changes only by its own command (`IUniverseUI.ThemeManager`) - the editor's theme
  changing leaves the scene as it is.
- A game's process no longer starts an application with no window for the scene's controls.
