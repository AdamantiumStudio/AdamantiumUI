### Added

- `ProgressBar.IndicatorBrush` and `RingProgressBar.IndicatorBrush`: what the filled part is painted with. Unset, it is the
  theme's accent, as before.
- `ScrollViewer.FollowsEnd`, set on a scroll viewer, an `ItemsControl` or a `ListBox`: what is scrolled to its end stays
  there as it grows - a chat, a log - and stays where it is once scrolled back.
- `EnumToBooleanConverter`: checks the radio button whose `ConverterParameter` names the bound value, and writes that value
  when the button is checked.
- `Hyperlink.IsEnabled`: false while the link's command cannot run.

### Changed

- The text of a `CheckBox` and a `RadioButton` goes on to the next line when it does not fit on one.

### Fixed

- The outer edge of a wide line along a curve - a `Path`, a `DrawingImage` - came out as a row of flats. It is round now.
- A `Hyperlink` whose command cannot run looked like any other and took the keyboard. It is dim, and a click, Tab and
  screen readers treat it as disabled.
- A `RepeatButton` repeats while Space is held on it, as it does under the mouse.
- In a `TreeDataGrid`, Right and Left in the expander's column open and close a branch; with whole rows selected, in any
  column.
- A `ProgressBar` whose `Minimum` or `Maximum` alone changed stayed at its old fill.
- A button pressed with Space lets go when the focus leaves it before the key is up.
