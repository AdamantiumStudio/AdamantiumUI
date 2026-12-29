### Added

- `Adamantium.UI3D`: the UI's ordinary 2D controls shown in a game's scene over its entities, under a `UIRoot3D`. A game
  that references the library has them drawn: the library names its processor, `ControlProcessor`, to the engine
  (`SceneRenderingProcessorAttribute`), and the game's universe attaches it. Controls of an entity that is not visible,
  or one above which is not, are not shown.
