### Changed

- Each UI instance's loop has its own binding queue: `DispatcherLoop.Bindings` (a `BindingUpdateQueue`) replaces the
  static `BindingUpdateQueue`. A layout pass applies only its loop's waiting bindings; a binding waits in the queue of its
  target's loop. One instance's frame no longer writes into another's elements.
- A binding whose target is no element - a brush, a row definition - waits in the loop of the element it belongs to.
  A binding whose element is in no instance's tree yet waits until the element joins one, then goes to that loop's
  queue. A target with no element at all takes its value at once.
- A broken binding is checked again by its own loop's flush, not by whichever loop flushes first.
- `MaxAppliesPerFlush` and `IsEmpty` are per queue.
- An in-process automation session with no application gives its windows a loop of its own and runs it as it settles.

### Fixed

- The content of a popup made in code and shown by a target is of its window's instance: the window's layer gives it
  the window's dispatcher. Before, nothing above it did, and what it posted waited for good.
