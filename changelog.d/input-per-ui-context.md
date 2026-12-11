### Changed

- **Pointers, the keyboard's focus and the keys pressed belong to a UI context.** `IUIContext.Pointers`,
  `IUIContext.Keyboard` and `IUIContext.Focus` are the context's own: two contexts - the application's windows and a
  universe's scene - keep apart what each pointer is over and holds, where the keys go, and the focus. In one
  application nothing changes: its windows share one context.
  - `PointerDevice.Current` is `IUIContext.Pointers`; a platform hands a window's pointer events to its context's.
  - `Mouse.Pointer` is `Mouse.PointerOf(element)`, the mouse of the element's context; in a handler, `e.Pointer`.
  - `KeyboardDevice.CurrentDevice` and `Keyboard.PrimaryDevice` are `IUIContext.Keyboard`. `Keyboard.Modifiers`,
    `Keyboard.IsKeyDown` and `Keyboard.IsKeyUp` are gone: ask the context's keyboard. `Keyboard.IsKeyToggled` asks the
    platform.
  - The focus is a `KeyboardFocus` (`IUIContext.Focus`): `Focused`, `Scope`, `IsFocusVisible`, `IsReturning`,
    `IsLeavingWindow`, `Reveal()`, `Reset()` (was `ResetFocus()`) and the `Moved` event (was `FocusManager.FocusMoved`).
    `FocusManager`'s methods that take an element - `Focus`, `Release`, `Return`, `LeaveUnusable`, `EnterWindow`,
    `LeaveWindow`, `TryRestoreFocus`, `GetFocusedElement`, `SetFocusedElement` - move the focus of that element's context;
    an element in no context has none.
  - `KeyboardNavigation.Move` and `MoveToArea` take the focus they move.
  - `FocusReturn.Capture` takes the focus it remembers.
  - A command run with no target and no source goes to the focus of the context whose UI thread runs it.
  - `Mouse.ScreenCoordinates` is where the platform has the mouse.
- `DragDrop.DoDragDrop` refuses a source in no UI context: no mouse carries its drag.

### Removed

- `Keyboard.IsKeyPressed`, its key states and its clock - nothing used them.
