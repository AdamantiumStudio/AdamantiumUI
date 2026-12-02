### Changed

- A `CollectionView` over a source changed on another thread - a game world's entities, changed on its own loop -
  follows it as an items control does: the changes are taken in on the thread that set the source, in the order they
  came, so the view never changes under a list reading it. A source that changes under its `SyncRoot`, as
  `TrackingCollection` does, is read under that lock. A change waiting when the view is filtered again, or given another
  source, is not taken a second time.
