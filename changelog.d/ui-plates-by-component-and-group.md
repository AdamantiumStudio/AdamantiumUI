### Added

- `UIRoot3DMap`: which `UIRoot3D` goes on which entities, written once by the world's code in markup. Each entry
  names a root type (`Root`) and its targets, any of which takes an entity in: `ComponentTarget` (every entity with
  the component, as it is given and taken off), `EntityTarget` (by name, followed as it is renamed, or by `Uid`) and
  `EntityGroupTarget` (every entity of the group, as entities join and leave it). One root on several targets is one
  entry; an entity two of its targets take in gets one root. A root is made only for an entity it goes on; the map
  itself is entries and targets, cheap to read as the code comes. The world's component changes are heard only while
  a map targets a component. The UI service leaving the world takes its roots off and lets the world's events go.
- A root links the resources it uses in its own markup, as any view does (`ResourceContext.Resources`, `ResourceLink`);
  its look comes from the scene's theme and those resources.
- `IMarkupSingleton`: a kind of object an assembly writes in markup once. The markup generator makes a file with one at
  the root a class filled from the markup as it is made, names it to the assembly (`MarkupSingletonAttribute`), and
  refuses a second file whose root is the same kind (AUI012); files of different kinds stand side by side.

### Changed

- The sandbox's scene roots live in `SceneUI/`: two roots instead of five, each linking its looks (`ScenePlates`), and
  `SceneRoots` mapping one over every light and one over the group of models it loads.
