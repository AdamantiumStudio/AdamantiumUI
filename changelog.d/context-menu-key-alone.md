### Fixed

- Shift+F10 opens the context menu only with Shift alone, and the menu key only alone. Ctrl+Shift+F10, Alt+Shift+F10,
  Ctrl+Apps and the like opened the menu too, and the key never reached a `KeyBinding` set for it.
- A `KeyBinding` for Shift+F10 or the menu key, set on an element with a context menu or between it and the focus,
  runs. The element the focus was in opened the menu first and the binding never ran.
- Automation's `DropOntoAsync` takes a part of an element (an `IElementPartPeer`, such as a link in a `TextBlock` or a
  mark a control draws) at the part's own middle, and drops onto such a part at its middle. It used the middle of the
  element that holds the part, so a drag of a mark started wherever the element's middle was. A drop before or after
  a part says that a part takes no side.
