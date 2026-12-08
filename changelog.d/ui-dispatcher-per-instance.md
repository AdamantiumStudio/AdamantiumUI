### Changed

- Each UI instance has a loop of its own: `DispatcherLoop` (was the static `LoopSignal`) belongs to the instance's
  `IDispatcher` (`IDispatcher.Loop`). An element finds it through `FundamentalUIComponent.Dispatcher`, an inherited
  property a root sets (a window from its context, an application its own), as `DataContext` is inherited. Two trees
  under two dispatchers wake, post and lay out on their own loops and never share a frame.
- `PostToLoop` on an element that is in no tree yet waits until the element joins one; `RunOnLoop` runs at once. An
  element taken out of a tree keeps the dispatcher it had.
- A timer, a collection changed on another thread and a binding learn their loop from the element they belong to, or
  from the thread they are made on (`DispatcherLoop.OfThisThread`), not from a process-wide loop. The splash window's
  tree is of the application's loop, which lays it out and draws it.
- An in-process automation session, released, drains its application's loop and lets go of the closed windows'
  elements, as the application's next frames would: no later test drains that loop for it.

### Added

- `LoopDispatcher`: a dispatcher that is only a loop, for an application with no window (headless, tests).
- `DispatcherLoop.PostOrRun`: posts to a loop, or runs at once where there is none.
- `DispatcherTimer(IDispatcherComponent owner)`: a timer that ticks on its owner's loop, asked at each tick - a control
  made off the loop it then lives on still ticks there.
- `IDispatcherComponent.PostToLoop`, `RunOnLoop` and `RequestFrame`: work for a component's loop, reached through the
  interface.
