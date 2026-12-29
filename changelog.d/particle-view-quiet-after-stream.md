### Fixed

- `ParticleView.IsQuiet` waits a life after the stream stops, not only after the last burst: a view whose `Rate` was
  set to 0 still has the particles the stream threw, and was called quiet while they lived. A view taken away or
  reused on `IsQuiet` no longer cuts a dying stream short.
