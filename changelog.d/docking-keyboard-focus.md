### Changed

- A docked panel the keyboard takes the focus into - by Tab or an arrow key, or into a view shown while the keys are in
  use, a put-away panel shown from its strip included - is the one worked in and wears the accent, as one touched with
  the mouse does. Focus given from code without the ring, put back as a window is raised again, or handed back as an
  overlay closes leaves the accent where it is.
- Focus handed back as an overlay closes is a return (`KeyboardFocus.IsReturning`), as focus put back by `Return` is.

### Fixed

- A window raised again gave the accent back to the panel last clicked in it, though a command, a pane opened or a pane
  docked since had made another one the panel worked in. Every way a pane becomes the one worked in is remembered for
  its window.
