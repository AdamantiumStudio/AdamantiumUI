### Added

- Automation: `AutomationElement.ClickAsync(x, y)` clicks at a point of the element, in its own units, as
  `HoverAsync(x, y)` points there; `DoubleClickAsync(x, y)` double-clicks there - both clicks in one command, so the
  second is counted as a double click's whatever the round trip takes. The `Click` command takes the point as its
  value, and a new `DoubleClick` command does the double click; a covered element refuses both, as it does a click.
