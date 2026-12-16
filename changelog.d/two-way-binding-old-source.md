### Fixed

- An element shown another object - its `DataContext` changed, or an object on its bindings' path replaced - no longer
  writes into the one it showed before. Its bindings move to the new object in turn: a new `Minimum` cut the value still
  shown, and the two-way binding wrote the cut value to the old object; a list given the new items let go of its
  selection and cleared the old object's.
