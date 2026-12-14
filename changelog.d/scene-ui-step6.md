### Fixed

- **The scene's controls animate in a universe drawing on demand.** A caret froze and a plate's transitions stood still
  until something else asked the universe for a frame. `UniverseUI.EndFrame` now asks for the next frame while an
  animation settles. While only endless tickers run, it wakes the universe at their step and ticks that step whole, not
  as a stall: a caret blinks every 0.53 s without the whole scene drawn every frame.

- **An Escape in one window no longer depends on a popup open in another.** The popups a stray press or Escape closes
  were kept in two lists for the whole process; they are now each popup layer's (`PopupLayer`).

### Added

- `AddEndlessTicker(advance, step)`: an endless ticker can say how often it changes anything, and
  `AnimationManager.EndlessStep` gives the shortest such step. A text box's caret declares its blink.
- **Popups on scene plates.** A drop-down, menu or any `Popup` a plate's control opens is the plate's: `UIRoot3D` is an
  `IPopupHost`. The popup stands in the plate's plane, turned and in perspective with it, and is kept inside the camera's
  view, flipped and capped as a window keeps it inside itself. It is found under the pointer before the plates, and a
  press beside the plates closes it as a press elsewhere in a window does (`PopupLayer.PressedOutside`).
- `PopupLayer.UpdateLayout(Rect)`: the window in the space the popups are laid out in, not only at the origin.
- `IRootVisualComponent.PopupRoots`: any root, not only a window, can show popups over its content; `IWindow.PopupRoots`
  moved there.

### Changed

- **The cursor is each instance's.** `Mouse.Cursor` and `Mouse.OverrideCursor`, one cursor for the whole process, are
  gone. `IUIContext.CursorState` holds an instance's cursor and override, and shows them on the root of the
  element that asked: a window through the platform, the scene's overlay through its universe's output.
  `CursorState.Of(element)` finds it (for an element in no tree, the instance whose thread this is).
  `IRootVisualComponent.ShowCursor` is the root's part. Breaking: code that set `Mouse.Cursor` or `Mouse.OverrideCursor`
  sets `CursorState.Of(element)?.Show(element, cursor)` or `.Override`.
- A scene control's cursor reaches the panel the universe is shown in through `UniverseOutput.Cursor`. Off the plates the
  output's own cursor, the game's, comes back. `UIUniverseOutput.Cursor` sets its element's cursor on the element's
  thread, not the universe's.
- **The scene's controls draw over the editor's tools in the scene:** icons, handles and the selection's outline no longer
  cover a plate or its popup. `ControlProcessor.Order` is 200, after the tools overlay (100). Only what the tools draw on
  top, the orientation cube, goes over them (AdamantiumEngine `ToolsProcessor.DrawOnTop`).
- Where what the universe draws on top covers the pointer (AdamantiumEngine `ITopLayer`, the orientation cube), the
  scene's controls neither take the press or the wheel nor show hovered: a click on the cube turns the camera, even over
  a plate.
- A pointer's position in an element follows what the element is drawn in (`RenderParent`), as its world transform
  does: a control in a plate's popup gets the point on the plate's plane.
- The scene's controls give the device its color write mask back after drawing, as they give back depth and blend: a
  stage after them, as the tools drawn on top, no longer writes alpha into a frame that keeps it for the panel's fade.
