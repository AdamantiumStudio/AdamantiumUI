### Changed

- A `ContextMenu` whose `OpeningCommand` is an `IAsyncCommand` opens once the command has ended, so its rows can be read
  from elsewhere - another thread, a file - without the menu showing up empty or growing as they come.
