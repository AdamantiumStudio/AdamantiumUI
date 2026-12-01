### Changed

- `AudioPlayerControl` says what went wrong in its display, not in a bar above the player, so the player keeps its size.
  The display takes the theme's error background, and the error's title and detail stand where the track's title and
  song are, with a close button. A station that dropped and is being connected to again paints the display as a warning
  and shows the try where its song is. In the Line and Mini looks, which have no separate display, all to the right of
  the play button is painted; Mini says the error in a word or two and shows the detail in its tooltip.
- `AudioPlayerControl.DismissFailureCommand` clears `HasFailed`; the theme's close button binds to it.
