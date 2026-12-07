### Added

- The audio player's list takes drags: a row dragged moves to where it is dropped, and files dropped on the list -
  from the system's file manager - are put in there, in their order. Folders and other things dragged are not taken.
- `AudioPlayerControl.PlayTrackCommand` plays a track of the list from its beginning; a double click on a row and the
  theme's Enter on the row chosen run it.
- `AudioTrackItem.IsCurrent`: the row of the player's current track, which the theme marks in the accent.

### Changed

- A row chosen in the audio player's list is no longer the current track: a click only chooses it, and a double click
  or Enter plays it, as players do. Dragging a row to move it no longer switches what plays.
- Delete on the row chosen is the theme's key binding, not the control's own.

### Fixed

- The rows of the audio player's list no longer grow when their "−" shows on the row pointed at or chosen: it keeps its
  place on every row. A row dropped among them lands where the gap showed.
- A drag from another application no longer names an element of this one as its source (`DragDropEventArgs.DragSource`)
  when a press here never saw its release - a finger that scrolled a list instead of dragging its row.
