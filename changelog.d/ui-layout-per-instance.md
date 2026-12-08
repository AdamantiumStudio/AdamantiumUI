### Changed

- A tree's layout settling is told on its instance's loop: `DispatcherLoop.LayoutQuiescent` replaces the static
  `LayoutManager.Quiescent`. A theme swap listens on the loops of the windows it restyles; a settle in another
  instance no longer reaches it.
