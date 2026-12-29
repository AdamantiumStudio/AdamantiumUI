### Fixed

- `FileWindowPlacementStore` failed in an application published trimmed, where JSON by reflection is off: it reads and
  writes its file with code generated at build time. The file is the same.
