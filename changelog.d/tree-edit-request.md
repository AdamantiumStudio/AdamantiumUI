### Added

- `TreeView.ItemEditRequestedCommand`: runs with the selected item when it is asked to be edited - F2, or a mouse click
  with no keys held on the one item already selected that no second click follows within a double click's time. A drag
  or a double click asks nothing. What editing is, renaming say, is the command's; with none, F2 is left to others.
- A `MultiBinding`'s inputs may be an `<Ancestor/>` and a `<Self/>` written as elements, beside a `<Binding/>`.

### Fixed

- `{MultiBinding {Binding A}, {Ancestor T, B}, Converter=...}` written in braces compiles: its inputs were taken for
  properties it has none of, each failing with "Property  could not be found in MultiBinding".
- An element inside a `<MultiBinding>` that is not a binding is an error; it was dropped without a word, leaving the
  binding reading fewer values than written.
