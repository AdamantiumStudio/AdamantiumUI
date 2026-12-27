### Added

- `FlexPanel`: a row or a column where each child asks for a length (`FlexPanel.Basis`, or its own size), may give it up
  down to `FlexPanel.MinLength` - the lowest `FlexPanel.ShrinkPriority` first - and may take what is left
  (`FlexPanel.Grow`).
  The sandbox shows it on its Layout page.

### Changed

- The `Bar` and `Full` looks of `AudioPlayerControl` lay their parts out with it.
