### Changed

- **The macOS theme answers the pointer.** Its controls light up under the pointer, as in the other themes. Before, only
  the press changed them, so nothing showed whether the input reached a control until it was pressed. A disabled
  control does not react.
  - A shade off their rest under the pointer (darker in Light, lighter in Dark): push, repeat, toggle, drop-down,
    split and dual-selector buttons, the pop-up button, and the checkbox and radio boxes. The default (accent) button
    and checked controls take the accent a step darker. The stepper's arrows show a subtle plate.
  - The text field, password box, date and time fields, pickers and the stepper field: the border darkens.
  - The switch's groove takes a step off the window (new palette key `SelectionControlFillColorOffPointerOver`). A
    segmented control's segment shows a subtle plate. The pane divider takes the accent.

### Fixed

- A three-state macOS checkbox pressed while mixed went grey under its accent border: it darkens the accent, as a
  checked one does.
