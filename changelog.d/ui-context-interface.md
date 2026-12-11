### Changed

- **`IUIContext` is the UI context's public face; its class is internal.** Elements, applications, windows, window
  workers and universes take and give an `IUIContext` (`FundamentalUIComponent.UIContext`, `IUIApplication.UIContext`,
  `IUniverseUI.UIContext`, `AttachContextAndInitialize`, `GetWindowWorker`).
  - Make one with `IUIContext.Create(dispatcher, themes, resources, services, application)` in place of
    `new UIContext(...)`.
  - `UIContext.OfThisThread` is `IUIContext.OfThisThread`.
  - An application registers in its container its context as `IUIContext`, and its UI thread's dispatcher as
    `IDispatcher`: a service takes the context when it needs its themes or resources, the dispatcher when it needs only
    the UI thread.
