### Added

- An inspector tells the values an object has of its own from those of what it was made from:
  `PropertyGrid.Originals` (`IPropertyOriginals`) gives each object shown its original; a line with another value is
  marked in the accent color (`PropertyRow.DiffersFromOriginal`), and its reset button puts the original's value back.
- `UIApplication.OnShuttingDown`: called as an application goes, before its services let their resources go.

### Fixed

- An application closing freed its windows' graphics resources while its universes still drew; the universes stop
  first now.
