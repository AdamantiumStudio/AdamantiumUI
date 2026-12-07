### Added

- The audio player's list takes drags: a row dragged moves to where it is dropped, and files dropped on the list -
  from the system's file manager - are put in there, in their order. Folders and other things dragged are not taken.
- `AudioPlayerControl.PlayTrackCommand` plays a track of the list from its beginning; a double click on a row and the
  theme's Enter on the row chosen run it.
- A track added to the audio player's list while it is shown - dropped, or added by the application - is scrolled to.
- `AudioTrackItem.IsCurrent`: the row of the player's current track, which the theme marks in the accent.

### Changed

- A row chosen in the audio player's list is no longer the current track: a click only chooses it, and a double click
  or Enter plays it, as players do. Dragging a row to move it no longer switches what plays.
- Delete on the row chosen is the theme's key binding, not the control's own.

### Fixed

- The rows of the audio player's list no longer grow when their "−" shows on the row pointed at or chosen: it keeps its
  place on every row. A row dropped among them lands where the gap showed.
- A row could not be dropped after the last one of a list that scrolls: the gap a drag opens pushed the last row past
  the end of the scrolling. A virtualizing `StackPanel` now counts the gap in what scrolls, as `WrapPanel` did.
- `ItemsControl.ScrollIndexIntoView` / `ScrollIntoView` for an item just added to a list already shown did nothing: only
  the virtualizing panel was laid out again, and the scroll waited for the presenter's arrange. The panel's own arrange
  now makes it too.
- A drag from another application no longer names an element of this one as its source (`DragDropEventArgs.DragSource`)
  when a press here never saw its release - a finger that scrolled a list instead of dragging its row.
