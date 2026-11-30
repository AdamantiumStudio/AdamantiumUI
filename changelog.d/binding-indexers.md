### Added

- A binding path may index: `{Binding Hours[0]}`, `{Binding Crew[1].Name}`, `{Binding Limits[max]}` - an array, a list or
  any indexer taking a number or a string. It reads and writes like a member, follows the collection's
  `CollectionChanged` (or `PropertyChanged` with `Item[]`), and reads as nothing past the end or for a key that is not
  there. A data grid's column, a tree's children and a column's value type read the same paths.
