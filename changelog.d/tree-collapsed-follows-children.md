### Fixed

- A shut row of a `TreeView` or `TreeDataGrid` never got its expander when its node gained a first child later - an
  entity whose children a game's world adds a few frames after the tree is built - and kept it after losing its last.
  Every shown row now follows its children for its expander, from any thread.
