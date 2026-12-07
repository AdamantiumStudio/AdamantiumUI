### Fixed

- The print dialog's styles hold inside it alone, now that a space in a selector means "inside": every
  `ToggleButton.Tile` and `DropDown.Tile`, every `TextBlock.Label`, `.Hint` and `.Section`, every `Button.Link` and
  every disabled `NumericUpDown` of an application took them before.
