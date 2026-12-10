### Added

- `UIRoot3DMap`: which `UIRoot3D` goes on which entities, written once by the world's code in markup. Each entry
  names a root type (`Root`) and its targets, any of which takes an entity in: `ComponentTarget` (every entity with
  the component, as it is given and taken off), `EntityTarget` (by name, followed as it is renamed, or by `Uid`) and
  `EntityGroupTarget` (every entity of the group, as entities join and leave it). One root on several targets is one
  entry; an entity two of its targets take in gets one root. A root is made only for an entity it goes on; the map
  itself is entries and targets, cheap to read as the code comes. The world's component changes are heard only while
  a map targets a component. The UI service leaving the world takes its roots off and lets the world's events go.
- `UIRoot3DMap.Resources`: the scene's resources and styles, linked once by the map, as an application blueprint's are
  for the application - global to the scene's UI, every map's together, each held under its map and let go of with it when the code is replaced. A key two
  maps give is told in the log. A root's view model is drawn by a template the map's resources give; that template
  says `CanOverride="True"` for the map's styles to style what it builds. No root links resources of its own.
- `ResourceDictionary.Keys`: the keys of its own entries.
- `IMarkupSingleton`: a kind of object an assembly writes in markup once. The markup generator makes a file with one at
  the root a class filled from the markup as it is made, names it to the assembly (`MarkupSingletonAttribute`), and
  refuses a second file whose root is the same kind (AUI012); files of different kinds stand side by side.

### Changed

- The sandbox's scene roots live in `SceneUI/`: two roots instead of five, and `SceneRoots` mapping one over every light
  and one over the group of models it loads, linking their looks (`ScenePlates`) once.
