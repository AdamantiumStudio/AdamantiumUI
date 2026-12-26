### Changed

- The base of the controls (`UIComponent` through `Control`, with `ContentControl` and `ContentPresenter`) refers to no
  control built on it, so it can move into `Adamantium.UI.Core`: what it needs of them goes through interfaces placed
  beside it - `IContextMenu`, `IScrollViewer`, `ITextBlock`, `IFocusRingHost` - and through members a control
  overrides: `AutomationLabel`, `CollectAutomationPeers`, `ContentScrollOffset`.
- `InputUIComponent.ContextMenu` is an `IContextMenu`: its rows, its placement, whether it is open, the moment it is
  about to open, and opening it at an element, at a point or from the keyboard.
- The tooltip the service shows is registered by the base, beside `InputUIComponent.ToolTip`, which is written into it
  as before; `ToolTipService.ToolTipProperty` is that property. The service follows pointers into elements from when
  the library loads, and watches only the element whose tip waits or shows: where the pointer rests on it, the pointer
  leaving it and its tip cleared, which still takes the card down at once.
- A key tip is written into an access key the base keeps for automation, which reads it from there: what the ribbon
  shows and what automation reads stay as they were.
- The cue under a held contact is shown by the window it is held in; plain content shown with no template is put in a
  text block the controls library makes, as it loads.
