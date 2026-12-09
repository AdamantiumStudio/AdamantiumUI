### Changed

- A universe's scene controls live in its own instance of the UI, `UniverseUI` (`UniverseUI.Of(world)`): their loop is
  run by the universe's frames, on its thread, where they are laid out, recorded and drawn - the editor's loop no longer
  lays them out from what the universe's thread saw of the scene. Its themes and resources are its own: it starts on
  the theme the process's application wears, or the platform's in a game's process, and changes only by its own
  command (`UniverseUI.ThemeManager`) - the editor's theme changing leaves the scene as it is.
- A game's process no longer starts an application with no window for the scene's controls.
