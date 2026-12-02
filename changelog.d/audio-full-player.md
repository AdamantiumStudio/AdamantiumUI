### Changed

- The audio player is now two parts. The engine's `Adamantium.Pulsar.AudioPlayer` plays the list and holds all of the
  player's logic. The control is renamed `AudioPlayerControl`: it shows the `AudioPlayer` it is given in its new `Player`
  property and passes it what is pressed; its transport buttons follow the `AudioPlayer`'s commands. A view model that keeps the `AudioPlayer` keeps the music going while the
  control is not shown, and the list goes on to the next track while the control is away. With no `Player` given, the
  control makes its own while it is shown, as before. `AudioTrack` and `AudioRepeat` moved to `Adamantium.Pulsar`.
- `AudioPlayerControl.Playback` is read-only: it is the playback of the control's `Player`.
- The sandbox's audio page keeps an `AudioPlayer` in its view model. Closing the tab ends the music and lets the audio
  device go; the list, the current track and the settings stay.

### Fixed

- The player keeps one size in every look, whatever plays: no track, a file or a station. The format marks, the
  station's song and the live bar take their room even when they show nothing.
- An idle player page no longer redraws every frame: the busy arcs of the player and of `StationCatalog` turn only while
  a station connects or a search runs.
