### Added

- Letters typed at a `ListBox` or a `DropDown` go to the row that starts so, and the same letter again to the next one. A
  closed drop-down chooses the row, an open one lights it for Enter. Items shown by a template are found by
  `DisplayMemberPath`.
- `Home`, `End`, `PageUp` and `PageDown` select in a `ListBox` and walk an open `DropDown`; they only scrolled.
- `TitleBar` has `OverflowWindowCommands`, `HasOverflowWindowCommands` and `OverflowButtonWidth`; `OverflowPanel` is the
  row that shows as many commands as fit, for the caption and the ribbon's quick-access bar.

### Changed

- A `NumericUpDown` reads what is typed by its `StringFormat`: 35 in a percent format is 35 %, with the sign or without -
  it was taken as 3500 %.
- One `Escape` over the open list of an editable `DropDown` closes it and gives back what the box said. It took two.
- The "..." button of a window's caption shows only while some of its `RightWindowCommands` have no room, and its menu
  lists those. It was always there and listed all of them, while a narrow window cut the commands off.
- The label of an empty `TextBox` with `FloatingPlaceholder` stands in the middle of the field, not under it.
- The focus ring stands farther off a `CheckBox`, a `RadioButton` and a `ToggleSwitch`, clear of the label's last letter.

### Fixed

- A number in a format with words or a percent sign, "25 %" or "7 kg", could not be edited in place: what was typed was
  dropped.
- A `NumericUpDown` with its buttons over the number or under it pressed the number against its frame: it is as high as
  both lines need.
- A `SegmentedControl` filled by `EnumType` shows the names of the values' `Display` attributes, as a `DropDown` does.
- A `UniformGrid` with only `Rows` set shares the width out in a list too, unless the list scrolls sideways.
- An underline ends with the last word of a line, not with the space the line is broken at.
- A window drawn at another scale and back, on another monitor or in a zoomed page, draws its edges and lines on the new
  pixels: an underline stayed a pixel off.
- A `ProgressBar` at zero drew a line a pixel wide; a rectangle of no area paints nothing.
- A control's `FocusVisualStyle` changes its focus ring: the theme took the style off again.
