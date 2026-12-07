### Changed

- `Adamantium.UI3D` is a package of the UI, beside `Adamantium.UI.Core`, `Adamantium.UI.Markup`, `Adamantium.Navigation`
  and `Adamantium.UI.EventGenerators`, all built from this repository; the engine holds no UI. The scene's controls are
  drawn in a game that references the package: it names `ControlProcessor` to the engine by
  `SceneRenderingProcessorAttribute`. CI runs the UI3D tests; the scene's rendering tests are in
  `Adamantium.UI.GraphicsTests`.
