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

- Icons baked from drawings were thrown away whenever any palette was repainted, and stayed in the colors of the palette
  they were baked under for every instance: a bake is now of one instance's palette.
- A binding's `TargetNullValue` or `FallbackValue` given as a `{ResourceReference}` was remembered as missing when it was
  first asked for before its element had resources to look in.
- The drop cue of a tool bar tray and a drag ghost built from a template are of the instance of what they are for.
- An element waiting to be measured left its ancestors valid, and one measured meanwhile handed out a size cached from
  before: a tool panel folded against a side stayed as wide as its tabs lying flat. An ancestor of an element waiting
  to be measured now measures down to it, and hears of a child that changed there as if it had been measured on its own.
- `ZoomBox` fitting its content worked the scale out of two rooms - its own in the measure, the scroll viewer's view in
  the arrange - and could swap between the two for good: the measure now takes the view's frame off as the arrange
  found it.
- An element resized where it stood took everything it holds along as moved, and a text in it that changed its length
  cost the frame a walk instead of a patch.
- macOS theme: a large split button stood 4 px taller than a drop-down button beside it, and with a two-line label in a
  taller font it outgrew the band.
