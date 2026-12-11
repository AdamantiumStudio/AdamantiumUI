### Added

- Automation drags with the middle button: `AutomationElement.DragAsync(..., middle: true)`, `<Drag Middle="true"/>` in
  a scenario, `adam-auto drag ... --middle`.

### Changed

- A `NumericUpDown` with `IsDragScrubEnabled` is dragged with the middle mouse button; the left one places the caret and
  selects text, as in any text box. The drag takes the pointer from the press on, so nothing around the box pans. A
  finger and a pen drag it as before.
