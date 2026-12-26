### Added

- On a page in a browser a pane of a `DockingArea` can be torn off: it floats over the page in a window of its own size
  with a caption, is carried by the mouse and docked back. Before, it covered the whole page, with no way back.
- Sound plays on a page: `AudioPlayerControl` and `Spectrum` work there, with files and stations.

### Changed

- `StationCatalog`: the search has a row of its own, the country and the formats stand under it. In one row they covered
  each other in anything narrower than about 700.
- The "Add to quick access" row of a ribbon command's menu is disabled where the application has no quick access bar: it
  gave neither `Ribbon.QuickAccessItems` nor `Ribbon.AddToQuickAccessCommand` and does not handle
  `Ribbon.AddToQuickAccessRequested`.

### Fixed

- The right-click menu the themes give the commands of a `Ribbon` did not come: `Ribbon.CommandContextMenuTemplate` set
  by a style of the ribbon did not reach its groups.
- An attached property of an element's own type could not be written as an element:
  `<Ribbon><Ribbon.CommandContextMenuTemplate>` did not build.
- `TileSplit.Shares` in markup was not applied: each part added after it moved the shares on.
- A `ParticleView` made by an item template did not play.
- Fluent: the pin and the cross of the only tab of a strip were drawn dark on the accent in the light variant.
- `AudioPlayerControl` as a `Bar` showed nothing of a station that says no song: its name stands there now.
