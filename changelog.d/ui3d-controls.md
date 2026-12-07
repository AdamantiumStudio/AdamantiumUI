### Added

- `Adamantium.UI3D`: controls shown in a game's scene over its entities, on the UI's base. `UIComponent3D` is a
  `FundamentalUIComponent` and an `IUIComponent3D`; its properties are `AdamantiumProperty`s - styles, bindings,
  `DataContext` and inherited values as the 2D controls have them. A tree of controls stays within one entity: its root
  is a component of the entity, the rest are its visual and logical children. The controls are named with `3D` so
  neither a reader nor markup takes one for a 2D control: `TextBlock3D`, `ProgressBar3D`, `IconPresenter3D` (a picture
  from the assets), `Badge3D` (a background round a text), `Border3D` (a background and a padding round one child) and
  `StackPanel3D` (children one above another or side by side, with a spacing). Each control measures itself, takes the
  room it is given by its `HorizontalAlignment` and `VerticalAlignment` (stretched by default; a `Width` or `Height` of
  its own stands at the start) and draws itself through `IDrawingContext`; `FontFamily`, `FontSize` and `Foreground`
  are inherited down the tree, sizes are in points. The root stands against its entity's point moved by its `Offset` -
  by its alignment, centered above it by default - turned to the camera and as big on the screen however far it is,
  hidden by what stands in front of it unless it `ShowsThroughWalls`, not shown beyond its `FarthestDistance`, nor when
  the entity or one above it is not visible. A value set on a control is a change of its entity, and copying the entity
  copies its tree. `ControlProcessor`, knowing none of the controls by its kind, measures, places and draws them after
  the scene, allocating nothing a frame. A game that references the library has them drawn: the library names its
  processor to the engine (`SceneRenderingProcessorAttribute`), and the game's universe attaches it.
