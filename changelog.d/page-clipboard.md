### Added

- An application on a page in a browser copies to and pastes from the machine's clipboard, not only within itself. With the
  paste keys the text comes at once; the menu's Paste asks the browser, which may ask the user.
- `Clipboard.GetTextAsync`, for pasting where reading the clipboard takes time.

### Changed

- A dialog shown in a window of its own and fitted to its content cannot be resized, and has no minimize and maximize
  buttons.

### Fixed

- `Window.SizeToContent` was switched off as the window opened: a window with no size of its own came up at 800 by 600, a
  dialog in its own window at 440 by 260. A fitted window may now also be smaller than 320 by 120.
- A centered title was cut when the caption's buttons left it too little room round the middle; it moves aside now.
- A `BusyIndicator` with `IsActive="False"` stood still in sight. It is hidden now and holds its place.
