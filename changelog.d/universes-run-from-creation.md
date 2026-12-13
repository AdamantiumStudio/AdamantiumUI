### Fixed

- A universe made with `IUniverseService.CreateUniverseAsync` runs its loop at once, not only once a `UniverseHost` shows
  it. Work posted to it ran only after its view appeared, so an editor that opened on a code tab with the scene tab behind
  it waited for the game's code to move into the scene forever, its whole window locked.
- A universe whose making is cancelled just after `CreateUniverseAsync` takes it in is given back to the caller instead
  of being left in the service, where no one could remove it until the application's exit.
