### Changed

- **`IUniverseUI.RunIn(IUniverse)` replaces `UseServicesOf`.** A universe tells its instance of the UI the universe it
  runs in, and the instance takes what it needs from it: the application's container (`Container`) for the services
  the scene's controls resolve, and from the universe's own (`Satellites`) the watcher it asks for frames through. An implementation of `IUniverseUI` of its own implements `RunIn` in place of `UseServicesOf`.

### Fixed

- **The scene's UI wakes its universe.** A universe drawing on demand sleeps until asked for a frame. Work posted to its
  scene's UI from elsewhere, such as a theme or variant chosen in the window, waited for the next frame that something
  else asked for: input over the scene. The scene's UI now asks the universe it runs in for a frame when work is posted
  to it from another thread.
