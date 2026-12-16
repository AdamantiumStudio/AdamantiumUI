### Fixed

- A root of the scene's controls (`UIRoot3D`) with a `Margin` stands by itself against its entity's point, the margin
  only moving it off the point, or over it when negative: the root's own corner falls on whole pixels, and one turned
  in the world turns around its point. Before, the margin counted as a part of the root.
