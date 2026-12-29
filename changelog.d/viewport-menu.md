### Added

- `ContextMenu.OpeningCommand`: run as the menu is about to open with its `ContextMenuOpeningEventArgs`, so a view
  model can fit the rows to the point the menu opens at.

### Fixed

- A right-button drag that turns a `RenderTargetPanel`'s camera no longer opens the panel's context menu on release:
  only a right click that moved less than the drag threshold does.
- A universe hears the release of every button it saw go down, also when something else handled the release: a right
  click that opened a context menu left the universe's right button held.
