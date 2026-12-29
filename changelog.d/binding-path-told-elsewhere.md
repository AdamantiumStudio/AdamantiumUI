### Fixed

- A binding through an object that is not there yet (`{Binding Place.Height}`), or one that tells nothing of its own
  changes, follows a change told on another thread: it was dropped, and the target stayed at the value it had.
