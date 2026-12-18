### Added

- `MarkupReloadReport.IsWhole`: whether every live view shows the whole saved version of a markup file. When it does not
  (the root changed, a map of plates was edited, a part could not be patched in), only the code built again does.

### Changed

- A plate in the scene takes an edit of its `Offset` or `Rotation` in place: the place it stands at moves, unless the
  model keeps it where it was dragged.

### Fixed

- Markup hot reload follows a file apart for each load of its code: an edit is made of the types of the code it is in,
  not of the code before or after it, and code that is unloaded is let go of with its files. It was held for good.
