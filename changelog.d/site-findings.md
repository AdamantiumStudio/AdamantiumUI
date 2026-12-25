### Added

- Letters typed at a `ListBox` or a `DropDown` go to the row that starts so, and the same letter again to the next one. A
  closed drop-down chooses the row, an open one lights it for Enter. Items shown by a template are found by
  `DisplayMemberPath`.
- `Home`, `End`, `PageUp` and `PageDown` select in a `ListBox` and walk an open `DropDown`; they only scrolled.
- `TitleBar` has `OverflowWindowCommands`, `HasOverflowWindowCommands` and `OverflowButtonWidth`; `OverflowPanel` is the
  row that shows as many commands as fit, for the caption and the ribbon's quick-access bar.
- `IconPresenter.PathSize`: the side of the square a path was drawn on, from which the icon is scaled to the presenter's
  size, as a picture is.
- A `TreeDataGrid` writes itself to a file: `ExportCommand`, or `ExportToFileAsync`, asks for a workbook or CSV, marks the
  CSV for a spreadsheet, and says why a file could not be written in a bar over the rows (`ExportError`).
- `TextEffect.Foreground` takes any brush: a gradient or a picture spans the letters of the range. It took one color.

### Changed

- A `NumericUpDown` reads what is typed by its `StringFormat`: 35 in a percent format is 35 %, with the sign or without -
  it was taken as 3500 %.
- One `Escape` over the open list of an editable `DropDown` closes it and gives back what the box said. It took two.
- The "..." button of a window's caption shows only while some of its `RightWindowCommands` have no room, and its menu
  lists those. It was always there and listed all of them, while a narrow window cut the commands off.
- The label of an empty `TextBox` with `FloatingPlaceholder` stands in the middle of the field, not under it.
- The focus ring stands farther off a `CheckBox`, a `RadioButton` and a `ToggleSwitch`, clear of the label's last letter.
- `CurveBase.Samples` is 0 by default: a curve takes as many points as its bends and its size on screen need, where 32 left
  corners on a long one. `BezierCurveBase.AppendCurve` is given the number of steps.
- `TintOpacity` of a `LiquidGlass` material is as strong as it says; the shader halved it.
- `AttachStyles` and `DetachStyles` of an element are internal: the theme takes off what they put on. A style for one element
  goes into its `Styles`, which the theme leaves on, above its own.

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
- The menus, drop-down lists and tooltips of the macOS theme are read over dark content in light, and over light in dark:
  their glass took most of its color from what was behind.
- A picture with margins round it stands on whole pixels: its edge had a step in it at some scales.
- `Image.StretchDirection` holds for the picture drawn, not for the size of the element alone.
- Letters filled by a brush are printed with their reflection.
- The parts of a color glyph that take the text's color are drawn under a brush too, in the color it has there.
- A theme changed while the keyboard focus was shown could leave "Switching theme…" on the window.
- A file saved through the Linux portal has the extension of the kind chosen in the dialog.
