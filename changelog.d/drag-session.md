### Changed

- The drag belongs to the UI context, not the process. The state of a drag in flight moved from the static `DragDrop` into
  `DragSession`, which implements the new `IDragSession` and which the context exposes as `IUIContext.Drag`. Every window
  of an application shares one context, so a drag still goes from window to window. A universe's scene has its own
  context and drags on its own. `DragDrop` keeps the attached properties, `DoDragDrop`, `GetDragHandles` and the native
  drop target registration.
- `IUIContext.Create` takes the context's `IDragSession` (pass `new DragSession()`).
- An element in no UI context starts no drag, since it has no pointer or focus either.
