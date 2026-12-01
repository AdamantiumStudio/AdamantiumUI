### Added

- `StationCatalog` (Adamantium.UI.Audio): a list of internet radio stations to add to a player - each `RadioStation`
  with its name, genres, format, bitrate and country, and a button that runs `AddCommand` with it. A station of a
  format the player does not play (`RadioStation.IsPlayable`; MP3, Ogg Vorbis and Opus are played) is faded and its
  button off. Above the list: a search (`SearchText`), a country (`Country`, from `Countries`, none for any) and the
  formats (`SelectedCodecs`, from `Codecs`) in a split button that selects many. The catalog asks for a search by
  `SearchCommand` - when first shown, when the country or the formats applied change, and when typing pauses; once a
  loop turn, after its bindings have written the choices back, and once its command is bound if it was not - and the
  application fills `Stations`, saying `IsSearching` meanwhile. `RadioStation.ToTrack()` gives the station as a
  player's track.
- The sandbox's AudioPlayer page has a catalog of stations from the Radio Browser directory under the player.
