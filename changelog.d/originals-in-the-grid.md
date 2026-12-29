### Added

- A property grid's default values may differ from object to object: `PropertyGrid.DefaultValueSource`
  (`IDefaultValueSource`) gives a line its default for the object shown, ahead of `PropertyDefinition.DefaultValue`. The
  line is modified by it and reset to it; `PropertyRow.HasDefaultFromSource` lets a style tell such lines apart, and the
  class `PropertyName` on a line's name in every theme lets it restyle the name alone.
- `PropertyDefinition.TryReadValue` reads what a line would show of any object.
- `UIApplication.OnShuttingDown`: called as an application goes, before its services let their resources go.

### Fixed

- An application closing freed its windows' graphics resources while its universes still drew; the universes stop
  first now.
