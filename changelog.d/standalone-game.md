### Added

- An installed application goes by a name of its own, `Adamantium.InstalledApplicationName` in its runtime
  configuration: `ApplicationData.Folder` takes it, and the logs go there instead of beside the program, whose folder is
  signed or read-only (`ApplicationData.InstalledName`).

### Fixed

- The outline of a Fluent or Graphite window broke off at the rounded corners of its content: it is drawn over the
  content now, as in the macOS theme.
