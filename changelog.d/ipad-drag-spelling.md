### Added

- iPadOS: drags to and from other applications. A source with `DragDrop.AllowExternalDrag` is lifted by a finger held
  on it, or by the mouse at once; files, pictures, text, HTML, RTF and links dropped on a window reach `DropCommand` as
  on the other systems. The user's own files are opened where they are, what an application only has in memory comes as
  a file in the temporary folder.
- iPadOS: the system's spelling, for `SpellCheck`, and its words to complete one (`ISpellChecker`, `IWordPredictor`).
  In a text box whose spelling is checked the keyboard on the display suggests words and corrects them; in others it
  still leaves what is typed alone.
- `INativeDragDrop.BeginsDrags`, for a platform that begins drags out of a window by itself, and
  `IDragSession.TryOfferToSystem`, `HandToSystem` and `TakeBack`, by which it asks what is dragged, takes it over or
  leaves it. There `DragStartedCommand` runs as the source is lifted; one let go of again ends with
  `DragDropEffects.None`.

### Changed

- A drag from another application over a window is answered for the point it is at, no longer for the previous one,
  where the system asks on the thread of the elements.

### Fixed

- macOS: a drag of a bare string, or of several, reaches other applications as text, as on Windows and Linux.
- What another application drags over a list is placed by where that drag is, not by where a finger last pressed a
  source, and leaves a drag of the application's own alone.
