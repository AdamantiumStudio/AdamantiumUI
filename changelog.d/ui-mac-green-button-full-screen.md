### Changed

- On macOS the title bar's maximize button takes the window to a full screen of its own, on a desktop of its own, as
  the system's green button does; held with Option it maximizes. `TitleBar.MaximizeButtonAction` says which, the
  platform's way until a theme or the application sets it; `WindowBase.ToggleFullScreen` goes to a full screen and back
  to how the window was.
- A double-click on the caption does what the desktop is set to: on macOS maximize, minimize or nothing, as Desktop &
  Dock has it (`SystemAppearance.CaptionDoubleClick`).
- Over a full screen the caption comes down, over the content, when the pointer reaches the top edge, and goes once it
  is below (`TitleBar.IsRevealedOverFullScreen`) - where the system shows none of its own there
  (`TitleBar.RevealsOverFullScreen`). On macOS a window drawing its caption shows the system's title bar over its full
  screen, which AppKit brings down under the menu bar.
