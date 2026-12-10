### Fixed

- Drawn where a debugger holds the game, the scene's controls laid out and recorded their trees anew on the host's
  drawing thread, beside the held universe thread that may be halfway through changing them. They now stand as the
  game's last frame left them: while `EntityServiceManager.DrawsAtBreakpoint` is set (AdamantiumEngine, merge together)
  `ControlProcessor` draws the record that frame applied and reads or changes nothing of the instance's trees.
