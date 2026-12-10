### Added

- A plate is written in markup, a file of its own as a view is: `UIRoot3D` derives from `View`, and `Target="Goblin"`
  (an entity's name) or `TargetId="..."` (its `Uid`) names the entities it goes on. The universe's UI service puts one on
  each such entity as the world's code is given and as entities come, and takes them off when that code is replaced or
  the entity leaves the world. An empty `Target` names no entity. A plate follows its entity's renames (the engine's
  `EntityManager.EntityRenamed`): renamed to a name a plate names, it takes that plate, renamed away, it loses it; the
  rename may come from any thread, the plates change on the universe's, in its next frame.
- `UIRoot3D.Component`: the type of the entity's component a plate's controls are bound to, as a DataContext comes from
  above; a `UniverseBinding` naming its own `Component` takes that one instead. The entity itself is reached through
  the component's `Owner`. `UIRoot3D.ComponentChanged` says it changed.

- A plate that stands turned in the world rather than facing the camera: `UIRoot3D.FacesCamera="False"` and
  `Rotation="0,45,0"` (degrees around the world's X, Y and Z). It stays as big on the screen near and far; turned in depth,
  it is hidden where it passes behind what the scene drew, as far in depth as the scene there. `Transform3D.Turn`: a
  turn in depth, given as a matrix, applied before the moves.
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
- A binding of a type deriving from `Binding` written with no prefix - `{UniverseBinding IsEnabled}` - is taken as a
  binding where markup judges the value before resolving it, as the condition of `x:Load`; it was refused there. Such a
  type is found as the transformer finds any type, through the assembly's lookups, no longer by a scan of its types.
- A plate of the world's code throwing as it is put on an entity is logged; the world's other entities are added, where
  the batch stopped.

### Changed

- `UIRoot3D` is a `View`, no longer sealed: a plate shows its content - controls, or a view model drawn by its template.
  `Child` is gone.
- The sandbox's scene plates are written in markup (`Plates/`): the sandbox hands its own assembly to the world as
  its code, and a light's plate shows the light's intensity. `DemoUniverse.LoadAndAddModel` takes the name the model's
  entity is given.
