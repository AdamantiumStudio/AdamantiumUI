### Changed

- The drag is its UI context's, not the process's: the state of the drag in flight moved from the static `DragDrop`
  into a `DragSession` the context keeps. Every window of an application shares one context, so a drag still goes
  from window to window; a universe's scene, with its own context, drags on its own. `DragDrop` keeps the attached
  properties, `DoDragDrop`, `GetDragHandles` and the native drop target registration.
- `IUIContext.Part<T>()`: state a higher layer keeps per context, made the first time it is asked.
- An element in no UI context starts no drag, as it has no pointer or focus.
