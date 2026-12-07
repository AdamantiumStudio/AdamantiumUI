### Added

- `TreeDataGrid.ItemActivatedCommand` and `ItemActivated`, as on `ListBox` and `TreeView`: a double click on a read-only
  cell, or Enter on the active row while nothing is edited, opens the row's record. Enter steps down the rows as before
  when nobody listens; a double click on an editable cell still edits it.

### Fixed

- A flat `TreeDataGrid` (no `ChildrenPath`, `HasChildrenPath`, `ChildrenSelector`, key relation or groups) keeps no
  expander strip in its first column. The column drew its content 16 px in from its edge, so an icon column of a list
  stood at its right edge instead of its middle.
- A star or pixel `GridLength` with a fraction (`Width="0.5*"`, `Width="12.5"`) parses under any culture. Under a culture
  with a decimal comma it threw "Cannot parse 0.5* as input for GridLength". A comma (`0,5*`) is refused as malformed
  markup rather than read as a thousands separator. The automation CLI reads `--timeout 1.5s` and `--dwell` the same
  way, and takes a negative, infinite or longer than about 24 days time for no time instead of crashing.
- A bare-type style written in an element's own `Styles` (`<TextBlock.Styles><Style TargetType="TextBlock">`) is about
  that element alone, so its setters now outrank a value the element inherits. They were taken for the type's default
  and lost to an ancestor's `Foreground`, so a setter or trigger in such a style did nothing. The same holds for an
  `ItemContainerStyle`, which a container takes into its own `Styles`.
- A style put in place of another in an element's `Styles` (`Styles[0] = style`) takes over: the old one's setters are
  undone and the new one's applied. The change was ignored.
- Two shapes of one form, drawn as instances of a shared mesh, keep their paint order around a shape drawn between
  them. The second was drawn under that shape whenever the first had been drawn earlier in the same group: a code
  editor's call-stack arrow a few lines above the stop hid the stop's arrow under its breakpoint dot.
- Two overlapping shapes of one form with a backdrop material each: the later one sees the earlier one behind it.
- The paint-order checks of instanced fills read what a shape draws rather than its element's box, so a shape drawn
  past its element's bounds keeps its place too.
