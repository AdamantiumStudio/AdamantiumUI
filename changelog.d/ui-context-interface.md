### Changed

- **`IUIContext` is the UI context's public face; its class is internal.** Elements, applications, windows, window
  workers and universes take and give an `IUIContext` (`FundamentalUIComponent.UIContext`, `IUIApplication.UIContext`,
  `IUniverseUI.UIContext`, `AttachContextAndInitialize`, `GetWindowWorker`).
  - Make one with `IUIContext.Create(dispatcher, themes, resources, services, application)` in place of
    `new UIContext(...)`.
  - `UIContext.OfThisThread` is `IUIContext.OfThisThread`.
  - An application registers its context in its container as `IUIContext`: services take that.
