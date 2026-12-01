### Added

- `TabControl.CloseTabCommand`: run with a tab's item once the tab is closed - after `TabCloseRequested`, unless
  canceled. A tab torn off into a window is not closed. The sandbox's gallery binds it: the audio page, its tab closed,
  ends its music.
- `DropDown.DropDownWidth`: the popup list's width, never less than the box's. Unset, the list fits the rows it shows,
  as before.
- `AudioPlayer.ListHeight` (default 240): the list no longer grows with its tracks; a longer one scrolls. A grip under
  the list, dragged, changes it - the player grows or shrinks by its list alone - no less than `MinListHeight`.
- A double click on a row of the player's list plays its track from its beginning.
- `AudioPlayer.RemoveTrackCommand` takes a track off the list. Each row has a "−" button, shown on the row pointed at
  and the one chosen; Delete on a row does the same.

### Changed

- `AudioPlayer.Volume` is 0.5 to begin with, not 1.
- The full look's display keeps the line for a station's song always, empty until the song is said: the player no
  longer changes height as one station follows another.
- `AudioPlayer` given a `Playback` that already has its `CurrentTrack` open - the application's, which went on playing
  while the player was not shown - takes that track up where it is: playing, paused, a station's song and what it is,
  not opened again from its beginning.
- The sandbox's AudioPlayer page is one for the application and holds the playback: the track or station playing goes
  on while another tab is shown, and the player shown again shows it. The list goes on to the next track once the page
  is shown again, not while it is away.

### Fixed

- `StationCatalog`: the country list has a set width, so it no longer changes as it scrolls; a rule parts the columns'
  names from the stations.
- Sandbox: a station already in the player's list can not be added again; its "+" is off until it is taken off.
