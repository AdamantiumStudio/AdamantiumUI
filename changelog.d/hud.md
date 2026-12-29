### Added

- `Hud`, a view of a game's controls drawn over everything its universe's outputs show - menus, a driver's gauges -,
  laid out over the whole output as a window's content is and taking its view model as a view does (`x:ViewModel`); and
  `HUDProcessor`, one an output, drawing the HUD its scene starts with (`Scene.Hud`), else the one the game's code starts
  with in any scene (`[assembly: StartupHud(typeof(...))]`), last of all, whatever stands nearer in the scene. With
  neither, it draws nothing. Other HUDs are swapped in and nested by their view models, as a window's views are.
- A view model a view names (`x:ViewModel`) in a universe's UI - a HUD's - is made by its widest constructor, given the
  universe it is shown in (`IUniverse`) and what else the universe can resolve, when no one has registered it.
- `HUDProcessor.ShowsOnlyWhilePlayed`: the HUD only while a game plays the output's scene (`Scene.IsPlayed`), as an
  editor's views show it; `HUDProcessor.Inset`: the HUD laid out that far in from the output's edges, clear of what its
  host draws over the scene there. A game's own output shows it always, over the whole output.
- A game's debugged universe draws its HUD by itself: `HUDProcessor` is found as the scene rendering processor UI3D
  declares, as `ControlProcessor` is.
