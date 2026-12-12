### Fixed

- **The scene's UI wakes its universe.** A universe drawing on demand sleeps until asked for a frame. Work posted to its
  scene's UI from elsewhere, such as a theme or variant chosen in the window, waited for the next frame that something
  else asked for: input over the scene. The scene's UI now asks its universe for a frame when work is posted to it from
  another thread. `WithUI` hands it the universe's `IUniverseWatcher` (`IUniverseUI.UseUniverseWatcher`); an
  implementation of `IUniverseUI` of its own implements `UseUniverseWatcher` too.
