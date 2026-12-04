### Changed

- `TreeView.ItemEditRequestedCommand` runs only on a click on the one item already selected that no second click
  follows; F2 is no longer the tree's own. A key for editing is a `KeyBinding` to the same command in the markup, so
  it can be any key.
