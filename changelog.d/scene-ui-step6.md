### Fixed

- **The scene's controls animate in a universe drawing on demand.** A caret froze and a plate's transitions stood still
  until something else asked the universe for a frame. `UniverseUI.EndFrame` now asks for the next frame while an
  animation settles. While only endless tickers run, it wakes the universe at their step and ticks that step whole, not
  as a stall: a caret blinks every 0.53 s without the whole scene drawn every frame.

### Added

- `AddEndlessTicker(advance, step)`: an endless ticker can say how often it changes anything, and
  `AnimationManager.EndlessStep` gives the shortest such step. A text box's caret declares its blink.
