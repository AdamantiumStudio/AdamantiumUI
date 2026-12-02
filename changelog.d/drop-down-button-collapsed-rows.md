### Fixed

- `DropDownButton`: a row collapsed by the author takes no room in the list - the list was virtualized, and a collapsed
  row kept its slot as an empty gap. A stack that is not virtualized puts no spacing before a collapsed row either.
- macOS theme: a `DropDown` row that cannot be chosen is grayed, as in the other themes.
