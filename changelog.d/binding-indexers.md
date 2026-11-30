### Added

- A binding path may index: `{Binding Hours[0]}`, `{Binding Crew[1].Name}`, `{Binding Limits[max]}`, `{Binding Cells[1,2]}`.
  Any indexer will do - an array of any rank, a list, a dictionary, an indexer of several parameters, one a type has
  only through an interface - and the text in the brackets is turned into each parameter's type by its `TypeConverter`
  (numbers, enums, `Guid`, `TimeSpan`, a type's own converter); of several indexers the most particular one the text
  fits is taken. It reads and writes like a member, follows the collection's `CollectionChanged` (or `PropertyChanged`
  with `Item[]`), and reads as nothing past the end or for a key that is not there. A data grid's column, a tree's
  children and a column's value type read the same paths.
