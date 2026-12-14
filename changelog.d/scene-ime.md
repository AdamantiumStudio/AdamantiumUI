### Added

- An input method composes for a field of a scene plate as for one of a window. What it composes on the panel the
  universe is shown in goes to the universe with the keys, and reaches the plate's focused field. The field's caret goes
  back to the panel's window, projected where the turned plate shows it. A password field on a plate turns the window's
  input method off while the panel holds the keyboard. The same holds for a universe of another process.
- `IRootVisualComponent.ShowInputMethodCaret` and `EnableInputMethod`: a window takes them itself; the scene's overlay
  hands them to its output. `InputMethod.SetCaretBounds` and the password, date and duration fields go through the root.

### Changed

- `IWindow.SetInputMethodEnabled` matches each off with an on: the input method is on again once every one that
  turned it off turned it back on, so a window's password field and a plate's no longer undo each other.
