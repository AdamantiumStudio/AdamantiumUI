### Fixed

- A universe made with `IUniverseService.CreateUniverseAsync` runs its loop at once, not only once a `UniverseHost` shows
  it. Work posted to it ran only after its view appeared, so an editor that opened on a code tab with the scene tab behind
  it waited for the game's code to move into the scene forever, its whole window locked.
