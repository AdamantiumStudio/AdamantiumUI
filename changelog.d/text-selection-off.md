### Changed

- Text in a `TextBlock` does not select unless it is asked to: `TextBlock.IsTextSelectionEnabled` is off by default, so
  a label shows the cursor of what it stands on, not the I-beam. It is inherited: set to `True` on what holds a text to
  be read, it turns selection on for all of it. The themes still turn it off in buttons, tabs, menus and list rows, and
  turn it on in the message of an `InfoBar` and of a web page's dialog.
