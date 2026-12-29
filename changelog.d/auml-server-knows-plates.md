### Added

- The AUML language server completes the path of a `UniverseBinding`: the members of the component it names, else of
  its plate's `Component`, else of the entity.

### Fixed

- The AUML language server built beside the engine's source lost `Adamantium.Localization` from its dependency list: it
  completed no attributes and no markup extensions, showed no hovers and reported no problems.
