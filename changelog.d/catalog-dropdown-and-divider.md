### Added

- `DropDown.DropDownWidth`: the popup list's width, never less than the box's. Unset, the list fits the rows it shows,
  as before.
- `AudioPlayer.RemoveTrackCommand` takes a track off the list. Each row has a "−" button, shown on the row pointed at
  and the one chosen; Delete on a row does the same.

### Fixed

- `StationCatalog`: the country list has a set width, so it no longer changes as it scrolls; a rule parts the columns'
  names from the stations.
- Sandbox: a station already in the player's list can not be added again; its "+" is off until it is taken off.
