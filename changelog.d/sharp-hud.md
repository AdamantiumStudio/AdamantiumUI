### Fixed

- A HUD over a view drawn in fewer pixels than its panel has (`RenderTargetPanel.ResolutionScale` below 1) is drawn in
  all of the panel's own pixels, over the scene stretched to them, so its text and lines stay sharp; in a game debugged
  in a process of its own too.
