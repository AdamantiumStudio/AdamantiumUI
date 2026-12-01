### Added

- A binding path may index: `{Binding Hours[0]}`, `{Binding Crew[1].Name}`, `{Binding Limits[max]}`, `{Binding Cells[1,2]}`.
  Any indexer will do - an array of any rank, a list, a dictionary, an indexer of several parameters (the keys parted
  by commas), one a type has only through an interface, which is then only read. The text of a key becomes the
  parameter's type: a whole number an `int`, else what the type's `TypeConverter` makes of it, else a string. It reads
  and writes like a member, follows the collection's `CollectionChanged` (or `PropertyChanged` with `Item[]`), and reads
  as nothing past the end or for a key that is not there. A data grid's column, a tree's children and a column's value
  type read the same paths. In markup a comma inside a path's brackets parts the index's keys for `Binding`, `Ancestor`
  and `Self`; an extension derived from them writes such a path quoted, `Path='...'`.
