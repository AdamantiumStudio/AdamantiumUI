### Added

- **Typing into the scene's controls.** A field of a plate clicked takes the keys and text of the output, as in a
  window: one types into it, and the game and the camera read no key while it has the focus. A click beside the plates
  takes the focus away, and the keys are the game's again. While a field has the focus, the window's shortcuts leave
  the keys alone: Delete deletes a letter, not what is selected. Shortcuts in the field read the keyboard's layout, so
  Ctrl+Z undoes on a German keyboard too.

### Changed

- A key given to a universe carries the modifiers held, whether the system repeats it, and when it was pressed.

### Fixed

- **The scene's controls follow a language chosen in the window at once.** Two things kept them stale until the
  pointer moved over the scene, in a universe drawing on demand. A wake raised on the universe's own thread inside a
  frame latched the scene UI's dispatcher, and nothing released the latch until the next frame, so work posted from the
  window, such as a language change, asked for no frame. `UniverseUI.EndFrame` now does what the application's loop does
  between frames (`RunBetweenFrames`), asks for a frame for work left posted, and skips asking only inside a frame. And
  text in letters not yet in the font atlas was drawn without them, with no frame asked for when they landed: the
  scene's control processor asks its output for one while letters are still being made, as the application's loop does
  for its windows.
- **A plate turned in depth is clicked where it shows.** A point on the screen was taken into an element by inverting
  its whole transform at the screen's depth. For a plate that does not face the camera, or any control turned with
  `RotationX`/`RotationY` and `Perspective`, that found the wrong control, and positions such as a slider's were off. The
  point is now found on the element's own plane along the line of sight. This covers hit testing, `GetPosition`,
  `TranslatePoint`, automation points and the automation's visible part of an element. Flat transforms find the same
  points as before.
- `KeyEventArgs.IsRepeated` was false on a held key's first repeat: the event was made before the key's state was
  updated, so it told of the press before. It is true from the first repeat on.
