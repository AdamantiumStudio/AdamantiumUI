### Added

- `DualSelector`: a button that drops two lists, each choosing one of its items apart from the other - a primary and a
  secondary choice of one thing. Each list has its items, its chosen item (two-way), a header and an item template
  (`PrimaryItemsSource`, `PrimarySelectedItem`, `PrimaryHeader`, `PrimaryItemTemplate`, and the same with `Secondary`).
  `PrimaryNoneContent` / `SecondaryNoneContent` add a row above a list that chooses nothing (`ClearPrimarySelectionCommand`,
  `ClearSecondarySelectionCommand`); without a second list it shows one. The lists scroll past `MaxDropDownHeight` (400 by
  default). Enter, Space, Alt+Down and F4 open it and the keyboard goes to the first list; Escape, F4, Alt+Up and a press
  elsewhere close it. Asked to open while disabled, it opens once enabled. Styled in the Fluent, Graphite and macOS
  themes; on the sandbox's Buttons page.
