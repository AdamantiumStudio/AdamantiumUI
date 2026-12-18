### Added

- `GroupDefinition`: a group of a `PropertyGrid` section's lines under a heading across the whole width, folded and opened
  by it. Bound to a flag, the heading has a switch, and with it off the lines are not shown. Its action is said in words,
  while the group is open. A group in a group is a foldable line, with a color (`Swatch`) before its name and its
  `Summary` at the right. In a list, each item's group folds on its own.
- `PropertySection.ActionText`: a word on the button in a section's header, in place of a picture.

### Fixed

- A `PropertyGrid` line's `Summary` changed by a binding is shown at once.
- A `PropertyGrid` following a list changed on another thread builds the list's lines on its own thread.
- A UI automation scenario whose application exits reports that, not a broken pipe.
- A `ToggleSwitch` with no content takes only its track's room in the Fluent and Graphite themes.
