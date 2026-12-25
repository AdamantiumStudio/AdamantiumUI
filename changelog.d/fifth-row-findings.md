### Fixed

- A filled path could have a column of stray pixels beside a slanted edge, where the edge fell on them exactly: the
  triangle of an `InfoBar`'s warning did.
- A `ColorPalette` of fewer than ten colors in a wide place spread its swatches over the whole width.
- An `Expander` of the macOS theme opened down whatever its `ExpandDirection` said.
- A `UniformGrid` threw in a place smaller than the gaps between its cells.
