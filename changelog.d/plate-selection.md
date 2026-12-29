### Added

- A plate put on by a map stands at a place of its own: a child entity of its entity (`ControlsPlace`, `UIRoot3D.Anchor`).
  Without a place saved in the model, the place is made where the markup's `Offset` and `Rotation` put the plate. An editor
  moves the place as an entity.
- The scene's controls tell the tools which entity a plate under a pixel, or inside a frame, stands for
  (`IControlsPicking`).

### Changed

- A plate's `Offset` and `Rotation` from its markup now go onto its place, which then turns with its entity.
