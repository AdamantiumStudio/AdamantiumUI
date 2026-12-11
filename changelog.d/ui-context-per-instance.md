### Changed

- **The tree inherits a UI context, not a dispatcher.** `UIContext` is now a class in `Adamantium.UI.Core`, one for each
  set of trees that live together: the application's windows, a universe's scene controls. It holds:
  - the `Dispatcher`, which brings work to its threads (`Invoke`, `Post`, `CheckAccess` and the loop);
  - its `ThemeManager` and `ResourceManager`;
  - its `Bindings`, `RenderMarks`, `Compositor`, `Animations`, `Discards` and `Parked`;
  - the services it `Resolve`s and the `UIApplication` that made it.
- Moving to the context:
  - `FundamentalUIComponent.UIContextProperty` replaces `DispatcherProperty`. Set `UIContext` on a root; its tree inherits
    it.
  - `element.Dispatcher` is now read-only, short for `element.UIContext.Dispatcher`.
  - What was `element.Dispatcher.Loop.Animations`, `.Loop.ThemeManager` and the like is now
    `element.UIContext.Animations`, `element.UIContext.ThemeManager`.
- `DispatcherLoop` is a loop again: its queue, its wakes, its thread and frame requests. What has only the thread finds its
  context with `UIContext.OfThisThread`.
- An application's `UIContext` is made with its dispatcher, as it starts (`Run`, or `InitializeWithoutRunning` in the
  designer), not in its constructor: before that it is null. What an application resolves while it is constructed comes
  from its `Container`.
- The `IUIContext` interface is gone. An application makes a `UIContext` on its dispatcher instead of implementing one.
  - `ThemeEngine` is now `ThemeManager`.
  - A window on the same trees' thread that talks to the desktop its own way, as the splash window does, takes
    `SharedThrough(dispatcher, services)`.
- A universe's scene controls (`UniverseUI.UIContext`, `IUniverseUI.UIContext`) live in a context of their own.
  - Their services come from the universe's, handed over by `WithUI` (`IUniverseUI.UseServicesOf`).
  - `SceneOverlay` no longer reports the application's context.
- `RenderDirtyScope.Context` replaces the settable `Loop`. `Loop` now reads the context's.
