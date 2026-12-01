### Fixed

- A popup's content and an adorner drew their children in the order they were added, not in the window's paint order:
  a child added after its siblings but lowered by `ZIndex` - a page's sheet behind its text - covered them. Both overlays
  now draw as the window does.
