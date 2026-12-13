### Fixed

- **The scene's controls animate in a universe drawing on demand.** A caret froze and a plate's transitions stood still
  until something else asked the universe for a frame. `UniverseUI.EndFrame` now asks for the next frame while an
  animation settles. While only endless tickers run, it wakes the universe at their step and ticks that step whole, not
  as a stall: a caret blinks every 0.53 s without the whole scene drawn every frame.

### Added

- `AddEndlessTicker(advance, step)`: an endless ticker can say how often it changes anything, and
  `AnimationManager.EndlessStep` gives the shortest such step. A text box's caret declares its blink.

### Changed

- **The cursor is each instance's.** `Mouse.Cursor` and `Mouse.OverrideCursor`, one cursor for the whole process, are
  gone. `IUIContext.Cursors` (`CursorState`) holds an instance's cursor and override, and shows them on the root of the
  element that asked: a window through the platform, the scene's overlay through its universe's output.
  `CursorState.Of(element)` finds it (for an element in no tree, the instance whose thread this is).
  `IRootVisualComponent.ShowCursor` is the root's part. Breaking: code that set `Mouse.Cursor` or `Mouse.OverrideCursor`
  sets `CursorState.Of(element)?.Show(element, cursor)` or `.OverrideCursor`.
- A scene control's cursor reaches the panel the universe is shown in through `UniverseOutput.Cursor`. Off the plates the
  output's own cursor, the game's, comes back. `UIUniverseOutput.Cursor` sets its element's cursor on the element's
  thread, not the universe's.
