### Added

- `UniverseBinding`: a binding written in the scene's controls whose path starts from the entity the plate stands over,
  or from that entity's component of the type `Component` names: `{UniverseBinding Current, Component=game:Health}`,
  `{UniverseBinding Name}`. It follows the plate moving to another entity and the component coming and going; all else is
  as on a `Binding`.
- The scene's controls take the resource dictionaries compiled into the world's code (`IWorldCode`: the game's and its
  mods' assemblies) - their styles and templates - and let them go when the code is replaced
  (`IUniverseUI.AttachResourcesOf` / `DetachResourcesOf`).
- Markup writes a binding of a type deriving from `Binding` as it writes a `Binding`: path, mode and the rest as on any
  binding, the type's own properties as on any extension; compiled and loaded alike.
- `BindingExpression.SourceRoot()`, `Reconnect()` and `ReconnectOnceInTree()`, for a binding to another kind of source,
  which says it cannot resolve through `Fail` and `Place`; `Binding.CopiedBindingInto` for such a binding's `Clone`.
- `Adamantium.UI3D` is in the `http://adamantium/ui` namespace of markup.

### Fixed

- A binding of `DataContext` waiting for its element to join a tree no longer waits twice, leaving a handler behind.
- A binding told to resolve again (`Reconnect`) while it was resolving - from another thread, the editor's inspector
  moving a plate - is resolved again, where the request was lost and the old source kept.
- The scene's controls take the dictionaries of a mod missing a dependency that do load; a dictionary whose constructor
  throws is logged, and the others are taken.

### Changed

- `UIRoot3D` is a `ContentControl`: a plate shows its `Content` - a view model, drawn by its template, or controls
  themselves. `Child` is gone.
