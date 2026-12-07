### Added

- `UIRoot3D`: ordinary 2D controls shown in a 3D scene over an entity. The root is a component of the entity and holds
  one tree - a `Border`, a `StackPanel`, a `TextBlock`, a `ProgressBar` - laid out flat and styled by the application's
  theme. Only the root stands in the scene: over its entity's point moved by `Offset`, as big on the screen near and
  far, hidden by what the scene drew in front of it unless `ShowsThroughWalls`, and not shown farther than
  `FarthestDistance`. Each root stands at a depth of its own, so the nearer one covers the farther. All the roots of a
  scene are laid out and drawn as one window's content is: one layout, one drawing; a moving camera rewrites one matrix
  a root.
- A process with no UI application - a game's - gets one with no window, on the platform's default theme, the first
  time the scene's controls are drawn.
- `Transform3D`: a `Transform` that also moves its element in depth (`TranslateZ`).
- `UIDepthTest` and `RenderUnitFactory(device, resources, UIDepthTest.Scene)`: the 2D renderer draws into a 3D scene
  against its depth, writing none. Overlapping pieces of one translucent stroke blend twice there.
- The sandbox's scene shows a plate of name and bar over each light and over the model.

### Changed

- `HeadlessApplication` moved from `Adamantium.UI.Automation` to `Adamantium.UI`: the scene's controls start it too.
