### Changed

- `AudioPlayer` given a `Playback` that already has its `CurrentTrack` open - the application's, which went on playing
  while the player was not shown - takes that track up where it is: playing, paused, a station's song and what it is,
  not opened again from its beginning.
- The sandbox's AudioPlayer page is one for the application and holds the playback: the track or station playing goes
  on while another tab is shown, and the player shown again shows it. The list goes on to the next track once the page
  is shown again, not while it is away.
