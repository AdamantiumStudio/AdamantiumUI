### Fixed

- **A style from a resource dictionary follows a theme swap.** A style an element takes from a dictionary, global or
  scoped, is the same object whatever the theme, so a swap kept it attached without applying its setters again. Its
  `{ResourceReference}` went on naming the old palette's brush, which the next variant no longer recolored: part of a
  look stayed in the old theme or variant. Such a style now applies again after a swap and reads the new theme's
  resources. Seen on the sandbox's scene plates, whose looks are global to the scene's UI.
