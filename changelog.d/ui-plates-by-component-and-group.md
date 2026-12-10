### Added

- A plate chooses its entities by more than a name. One naming no entity but a `Component` goes on every entity with
  that component, as it comes and as the component is given or taken off; the world's component changes are heard only
  while such a plate is in its code. `Target` names a group as well as an entity: the plate goes on every entity of the
  group of that name, as entities join and leave it and as the group goes.
- `[ClassValue]` on a property: the plain value a view's markup gives it on its root - text, or a type - is written on
  the generated class too, as `[MarkupValue("Property", value)]`, read before any instance is made. `UIRoot3D` marks
  `Target`, `TargetId` and `Component` so: a plate of the world's code is made only for an entity it goes on, no longer
  once per type as the code is given.
  A plate deriving from another names what it writes itself; a value markup cannot write on the class (a binding,
  `{x:Static}`) is warned of at build. A plate whose type does not load is logged, and the others are read.

### Removed

- `IUniverseUI.AttachResourcesOf` / `DetachResourcesOf`: the scene's UI no longer takes every dictionary of the world's
  code. A plate links the resources it uses in its own markup, as any view does (`ResourceContext.Resources`,
  `ResourceLink`); its look comes from the scene's theme and those resources.

### Changed

- The sandbox's five plates are two, each linking its looks (`Plates/ScenePlates`): one over every light, bound to the
  light, one over the group of models it loads.
