### Added

- **Typing into the scene's controls.** A field of a plate clicked takes the keys and text of the output, as in a
  window: one types into it, and the game and the camera read no key while it has the focus. A click beside the plates
  takes the focus away, and the keys are the game's again. While a field has the focus, the window's shortcuts leave
  the keys alone: Delete deletes a letter, not what is selected. Shortcuts in the field read the keyboard's layout, so
  Ctrl+Z undoes on a German keyboard too.

### Changed

- A key given to a universe carries the modifiers held, whether the system repeats it, and when it was pressed.

### Fixed

- `KeyEventArgs.IsRepeated` was false on a held key's first repeat: the event was made before the key's state was
  updated, so it told of the press before. It is true from the first repeat on.
