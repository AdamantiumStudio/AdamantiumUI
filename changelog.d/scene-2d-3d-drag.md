### Added

- Drag and drop between a window and a scene shown in one of its panels, in the same process. A drag of the window over
  the panel goes on among the scene's plates with the same data, and the window is told the effect the scene settled on.
  A drag leaving a plate goes on in the window from the panel, with the scene's data and ghost, and the source on the
  plate hears how it ended.
- Sandbox: the scene view has a card to drag onto a model plate's list and a list to drop a light's name in; both lists
  take what is dropped where the gap opened.
- `IDragBridge`: where a root that keeps its drags is shown in a window. It says whether the window's pointer is on the
  root itself, so a drag over the window's controls drawn above the scene goes on in the window. `UIUniverseOutput` is one; a scene's overlay
  finds it with `IRootVisualComponent.TryGetDragBridge`.
- `IDragSession.CarryOn` carries on a drag from another instance with its picture (`DragGhostPicture`).
  `IDragSession.DragOver`, `DragLeave` and `Drop` take another instance's drag over a root, as an OS drag is taken.
