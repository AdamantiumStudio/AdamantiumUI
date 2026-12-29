### Added

- `IDocument.SaveBeforeClosingAsync`: called instead of `SaveAsync` when the answer to closing is to save, for a document
  that has to end something first - a game running on it. `SaveAsync` by default.

### Changed

- `IDockingRegion.ActivePaneChanged` is raised when `ActiveDocument` changes with the same pane active, too.

- A `PropertyGrid` builds its rows once for all the lines that change together, by the next layout: each line turned
  visible, given its "..." button or made read-only built them all again at once.

### Fixed

- `IDockingRegion.ActiveDocument` is the document in front once a saved layout is loaded, or the tab before it closes with
  a tool active: it was one behind it in the same panel, so saving "the document" saved another than the one on screen.
- A `PropertyGrid` line whose `IsReadOnly` changes while it is shown turns read-only, or editable again, at once: the
  row stayed in the state it was built with.
- A `PropertyGrid` line whose own property - `IsReadOnly`, `IsVisible` - is bound to the view model with a
  `FallbackValue` shows the view model's value: every build of the rows read the fallback.
- A `PropertyGrid` opens with the `NameColumnWidth` it is given: until its grip was dragged, the names stood 140 wide
  whatever the width.
- A plate of the scene stands at its entity after the world's code is built anew: it was put at the world's origin.
