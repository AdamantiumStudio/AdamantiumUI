### Added

- `ItemsControl.DisplayMemberPath`, and so in a list box, a drop-down, tabs, a tree and every other items control: the
  path to the member of an item that is shown for it, with no template written. An editable drop-down finds what is typed
  by it, and automation names an item with no row yet by it.

### Changed

- `Slider.Value`, `ScrollBar.Value` and `Waveform.Value` bind two-way by default, as `TextBox.Text` and
  `RangeSlider`'s values do: a `{Binding}` with no `Mode` writes back what the user moves. A progress bar's stays one-way.

### Fixed

- An editable `DropDown` whose command took a typed value no item has went back to the item chosen before: the value stays
  in the box while `SelectedValue` holds it.
- A box that finds as typed (`DropDown.FindsAsTyped`) did not select what it says when the first press also made its window
  active, and what was typed went into the old name.
- Graphite, light and dark, and the dark Fluent: the part not reached yet of a slider, a range slider, a progress bar and a
  ring was all but the ground's own color. It has a color of its own there, `SelectionControlFillColorOff`, as in macOS.
