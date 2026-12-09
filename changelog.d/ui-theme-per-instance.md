### Changed

- Themes and resources are each UI instance's own. `DispatcherLoop.ThemeManager` and `DispatcherLoop.ResourceManager`
  are given by whoever makes the instance - the application gives its loop its own - and an element finds them through
  its dispatcher: `FundamentalUIComponent.ThemeManager` and `.ResourceManager`. A theme swap in one instance restyles
  that instance alone; a scene's controls keep their theme when the editor's changes.
- An element in no instance wears no theme: it is styled when it joins one, its own resources are taken in there, and
  the `{ResourceReference}`, `{ThemeResource}` and `{ObservableResource}` it was given are answered there. A brush or a
  drawing of no element takes the theme of the element showing it, or of the instance whose loop builds it.
- `ThemeManager` is made with the resources its themes go to and the roots a swap restyles:
  `new ThemeManager(resources, () => windows)`. `IThemeManager` tells its `ResourceManager`, and `Version` and
  `PaletteVersion` are the manager's, no longer static.
- A style set a library gives every theme (`AddStyleSetToThemes`) goes to the themes of every instance, those made later
  included.
- `UIComponent.DefaultFontFamily` is the font of the theme of the element's own instance, no longer static; a document's
  text of no element is set in `Theme.SystemDefaultFontFamily`.
- Content shown in a popup joins the instance of the window it is shown in, each time it is shown.

### Fixed

- Icons baked from drawings were thrown away whenever any palette was repainted, and kept the colors of the palette
  they were baked under for every instance: a bake is now of one instance's palette.
- A binding's `TargetNullValue` or `FallbackValue` given as a `{ResourceReference}` was remembered as missing when it was
  first asked for before its element had resources to look in.
- A strip of tabs folded against a side stayed as wide as its tabs lying flat - 104 px for a Fluent tool panel put away,
  where its turned tabs take 40. A `Grid` kept the larger of a child's two answers in one measure, the provisional one
  before its stars had a size among them, which a child can give from a stale cache: the real answer takes its place.
  A non-virtualizing `VirtualizingPanel` - a strip as wide as its widest tab - no longer ignores a child grown or shrunk
  while it arranges.
- The drop cue of a tool bar tray and a drag ghost built from a template are of the instance of what they are for.
