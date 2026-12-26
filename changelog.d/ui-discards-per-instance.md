### Changed

- Each UI instance's loop releases its own discarded elements: `DispatcherLoop.Discards` (a `DiscardQueue`) replaces the
  process-wide queue of `DiscardedVisuals`, with its own counts of discards and released batches, drained by its own
  frames on its own thread. An element discarded in no instance goes to the queue of the loop discarding it; one
  discarded off every loop is released at once, with the rest of its call. `DiscardedVisuals` keeps
  `Publish`, `PublishSubtree` and `ReleaseNow`; its `Discarded` event is raised by each instance for its own elements,
  and an instance's own listeners use `DiscardQueue.Released`.
- The views cached between visits are each instance's own: `DispatcherLoop.Parked` (`ParkedVisuals`, now an instance,
  found with `ParkedVisuals.Of(element)`), with a limit of its own.
- Layout managers are held by their instance's loop; a root in no instance keeps its own until it joins one. The
  process-wide table of layout managers is gone.
- A test runs two UI instances side by side on two threads - work posted to the loop, bindings, animations, layout and
  discards - and checks that neither reaches into the other (`TwoInstancesTests`).
- A layout manager is no longer made anew on every invalidation of a root in no instance.
