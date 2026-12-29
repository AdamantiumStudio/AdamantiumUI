### Added

- `KeyBinding.ReleasedCommand`: a key binding can hold its key. The command runs with the same parameter when the key is
  let go, or when its window stops being the active one first. A held key does not run the command again as it repeats.
  This is for a piano played from the computer keyboard, where a note sounds while its key is down.
