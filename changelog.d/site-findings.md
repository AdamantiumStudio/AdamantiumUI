### Added

- Letters typed at a `ListBox` or a `DropDown` go to the row that starts so, and the same letter again to the next one. A
  closed drop-down chooses the row, an open one lights it for Enter. Items shown by a template are found by
  `DisplayMemberPath`.
- `Home`, `End`, `PageUp` and `PageDown` select in a `ListBox` and walk an open `DropDown`; they only scrolled.

### Changed

- A `NumericUpDown` reads what is typed by its `StringFormat`: 35 in a percent format is 35 %, with the sign or without -
  it was taken as 3500 %.
- One `Escape` over the open list of an editable `DropDown` closes it and gives back what the box said. It took two.

### Fixed

- A number in a format with words or a percent sign, "25 %" or "7 kg", could not be edited in place: what was typed was
  dropped.
- A `NumericUpDown` with its buttons over the number or under it pressed the number against its frame: it is as high as
  both lines need.
- A `SegmentedControl` filled by `EnumType` shows the names of the values' `Display` attributes, as a `DropDown` does.
- A `UniformGrid` with only `Rows` set shares the width out in a list too, unless the list scrolls sideways.
