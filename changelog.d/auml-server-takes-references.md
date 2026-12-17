### Added

- A host that builds a project itself tells the AUML language server what it compiles it against, in the
  `references` of `initializationOptions`. The server then reads the types from those assemblies and the project's
  source: completion and checks work before the first build, and with no `bin` folder at all. Without them it looks for
  the build output, as before.
