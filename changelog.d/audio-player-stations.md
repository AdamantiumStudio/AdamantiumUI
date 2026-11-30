### Added

- `AudioPlayer` plays internet radio stations too - Icecast and SHOUTcast streams of MP3, Ogg Vorbis and Opus, by the
  Pulsar engine's `AudioPlayback.Open(Uri)`. A station is a track of the list like a file: `AudioTrack(Uri, name)`, with
  its `Address` and `IsLive`; `Source` takes an http or https address as a station. It is read once listed - its codec
  and bitrate, and the name it says, shown where it was given none - and its `AudioTrackItem` says so (`IsLive`,
  `Kilobits`). Playing one, the player says
  it is live (`IsLive`), the song it says (`StreamTitle`), what is buffered (`Buffered`), and while it is connected to
  again after a drop, the try it is at (`IsReconnecting`, `ReconnectAttempt`, `ReconnectAttempts`). Why one did not play,
  or stopped by itself, is `Problem`, beside `FailedTrack`; one that does not answer, or sends what does not play, is
  passed by as a broken file is. Play while one connects ends the wait, as stop does; previous on one plays the track
  before however long it was listened to; repeat is not of a station. The list counts its stations (`StationCount`).
- The theme draws a station in each of the four looks, as the time a file has: "on air" before its format, its song
  under its name - in `Bar` and `Line` running, as a `Marquee`, where it does not fit; in `Mini` in a tooltip -, how long
  it is listened to and what is buffered, a striped bar where the position is, and while it connects that it does. What
  went wrong is said in the words of its `Problem`, a station's by its host; a drop by a warning with the try it is at.
  The list's header says how many of it are stations, a station's row its bitrate and "live" for its length.
### Changed

- `AudioPlayer`'s `Full`, `Line` and `Mini` looks are as wide as their mockups - 560, 520 and 220 - at the start of
  their place, whatever plays: the width no longer jumps from track to track. An application gives them another
  `Width`. `Mini`'s position takes what is left of its width; `Bar` takes its row's width, its song a width of its own.

### Added

- The sandbox's audio page lists three stations after its files, and adds many files at once.
