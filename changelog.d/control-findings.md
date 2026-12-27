### Added

- `TextBoxBase.SelectsAllOnFocus`: the box selects all its text as the keyboard comes to it, so what is typed replaces
  it - a name being changed in a tree's row. A press still puts the caret where it lands.

### Changed

- A docking pane, or a whole panel, that may not float is carried like any other and docked where it is allowed; let go
  elsewhere, it goes back to the place it came from. Before, `Pane.Allowed` without `Floating` meant it could not be
  moved at all. One allowed nowhere still stays where it is.
- `PropertyGrid.HideDefaultValues` hides the lines of any object, not only of an inspected element: those whose
  definition states a `DefaultValue`, or whose grid has a `DefaultValueSource`, and which stand at it.
- A markup binding on a plain property - one with no `AdamantiumProperty` - fails the build and names the property. It
  used to fail when the page was opened.
- `{ObservableResource Key}` whose key no resource has is written to the binding trace.

### Fixed

- `PaneGroup State="Collapsed"` in markup was ignored: such a panel now starts put away at its edge.
- A `PropertyGrid` that makes its own lines showed no X and Y of a vector, and of a gradient's points only `Is Zero`: a
  struct opens into its public fields and the properties that can be set.
- The kinds a brush line offers included the brushes the canvases draw themselves with, which paint nothing elsewhere,
  and a `BrushDefinition` with no `Kinds` offered none.
- A number an object did not take - below zero for a `uint`, past a setter's own limit - stayed in the property grid's
  line. The line shows what the object holds.
- The icon of an `OverlayWindow` given as path data was shown as its text: it is drawn, as a tab's is.
- A `ColorPickerButton` with no size given shrank to a strip.
- Closing a tab while the keyboard was on another, unselected tab moved it to the selected one.
- A tab, or a panel by its caption, pulled so hard that the first move was already past its edge was not torn off.
- A press on a `TreeView` row chose nothing when the tree had been scrolled a page or more under a still pointer.
- Rows arranged in parallel that show one icon given as path data - a theme's - could fail with a
  `NullReferenceException` or measure the icon wrong.
- A `Grid` whose star columns or rows had a minimum on one and a maximum on another could make them wider together than
  the grid.
- The parts of an `AudioPlayerControl` ran over each other in a narrow place: its display in the `Bar` look and its
  spectrum in the `Full` one give up width.
- In a browser, Tab after a click where a window has nothing went past its first element, and past the window if it had
  no other.
