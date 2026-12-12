### Fixed

- **A style from a resource dictionary follows a theme swap.** A style an element takes from a dictionary, global or
  scoped, is the same object whatever the theme. A swap therefore kept it attached without reading its resources
  again: its `{ResourceReference}` went on naming the old palette's brush, which the next variant no longer recolored,
  and part of a look stayed in the old theme or variant. After a swap, such a style now follows it: its
  `{ResourceReference}` setters, its bases' too, take their resources from the new theme (`ISetter.FollowThemeSwap`).
  A resource the new theme does not have is taken back rather than left naming the old palette. Nothing else is
  applied again: triggers and values made per element stay as they are. Seen on the sandbox's scene plates, whose
  looks are global to the scene's UI.
