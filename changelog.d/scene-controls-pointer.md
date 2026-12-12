### Added

- **The scene's controls take the mouse.** A universe made `.WithUI()` hands the mouse over each output to the controls
  shown there, before the game, the camera and the tools read it. Plates are hovered, pressed, clicked, double-clicked
  and turned with the wheel as in a window, at the points of the last frame's layout. Over a control, or from a press
  on one until every button is let go, the pointer is the controls': the game sees no press nor wheel there. A press
  beside the plates stays the game's until it is let go, and the plates see the pointer gone meanwhile.
  - Plates facing the camera only. Plates turned in the world are found as if they faced it.
  - A plate behind a wall is still found under the pointer: its controls are found without the scene's depth.
  - While the universe holds the pointer (mouse look), no plate takes it.
