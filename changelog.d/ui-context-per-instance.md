### Changed

- **The tree inherits a UI context, not a dispatcher.** `UIContext` is now a class in `Adamantium.UI.Core`, one for each
  set of trees that live together: the application's windows, a universe's scene controls. It holds:
  - the `Dispatcher`, which brings work to the trees' thread and runs its frames;
  - its `ThemeManager` and `ResourceManager`;
  - its `Bindings`, `RenderMarks`, `Compositor`, `Animations`, `Discards` and `Parked`;
  - the services it `Resolve`s and the `UIApplication` that made it.
- Moving to the context:
  - `FundamentalUIComponent.UIContextProperty` replaces `DispatcherProperty`. Set `UIContext` on a root; its tree inherits
    it.
  - `element.Dispatcher` is now read-only, short for `element.UIContext.Dispatcher`.
  - What was `element.Dispatcher.Loop.Animations`, `.Loop.ThemeManager` and the like is now
    `element.UIContext.Animations`, `element.UIContext.ThemeManager`.
- **The dispatcher is the trees' thread, and only it.** `DispatcherLoop` and `LoopDispatcher` are merged into
  `UIDispatcher`, the one `IDispatcher`:
  - what was `dispatcher.Loop.Post`, `.Loop.Request`, `.Loop.Drain` and the like is now `dispatcher.Post`,
    `dispatcher.Request`, `dispatcher.Drain`; `IDispatcher.Loop` is gone;
  - `Invoke` runs work on the trees' thread at once when called there, queued from elsewhere (what `IDispatcher.Post`
    did); `Post` always queues it for the next frame;
  - `Run`, `IsRunning`, `MainThread`, priorities and delegate-with-arguments overloads are gone: they were the window
    system's.
  - The element's `RunOnLoop` is `RunOnUIThread`.
- **The window system's thread is the platform's: `IWindowSystem`.** The connection to the system's windows - Win32,
  Wayland, AppKit, and UIKit or Android later - pumps their messages on a thread of its own and runs the work queued to
  it: `IApplicationPlatform : IWindowSystem` (`Invoke`, `InvokeAsync`, `CheckAccess`, `VerifyAccess`).
  - `IUIApplication.WindowSystem` replaces `ExecuteOnUIThread` and `ExecuteOnUIThreadAsync`.
  - `IWindow.WindowSystem` is the window system a window is shown through: set by its creator before it is shown, the
    application's otherwise. Show and close a window from the trees' thread with `window.WindowSystem.InvokeAsync`.
  - `IWindowPlatformService.GetWindowWorker` takes the window system the window is shown through.
  - `Adamantium.UI.Threading.Dispatcher`, its static `CurrentDispatcher` and `DispatcherSynchronizationContext` are
    gone. Take the dispatcher of the element or context at hand; an application's services take its `UIContext` from
    its container, where the application registers it as it starts.
  - `IApplicationPlatform.IsOnUIThread`, `Signal` and `Signaled` are gone: `CheckAccess`, and the platform's own queue.
- **A thread finds its context through its synchronization context.** `UIContext.SynchronizationContext` is installed by
  whoever works the context's trees; `UIContext.OfThisThread` reads it. `LoopSynchronizationContext` is gone.
- An application's `UIContext` is made with its dispatcher, as it starts (`Run`, or `InitializeWithoutRunning` in the
  designer), not in its constructor: before that it is null. What an application resolves while it is constructed comes
  from its `Container`.
- The `IUIContext` interface is gone. An application makes a `UIContext` instead of implementing one.
  - `ThemeEngine` is now `ThemeManager`.
  - `IResourceManager.Loop` is `Dispatcher`.
- The splash window lives in the application's context and is shown through a window system of its own
  (`window.WindowSystem`): it has no dispatcher or context of its own any more.
- A universe's scene controls (`UniverseUI.UIContext`, `IUniverseUI.UIContext`) live in a context of their own.
  - Their services come from the universe's, handed over by `WithUI` (`IUniverseUI.UseServicesOf`).
  - `SceneOverlay` no longer reports the application's context.
- `RenderDirtyScope.Context` replaces the settable `Loop`; `RenderDirtyScope.Dispatcher` reads the context's.
