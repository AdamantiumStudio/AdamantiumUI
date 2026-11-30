### Fixed

- `{ThemeResource}` on a property of a color - a `PatternBrush`'s `Color1` and `Color2`, a swatch's `Color?` - pushed
  the theme's brush as it was, and reading the color threw `InvalidCastException`. It now gives the color of the
  theme's solid brush, its opacity in the color's alpha, and follows that brush as the theme recolors it in place (a
  new accent) or a theme is swapped in. A brush of no one color - a gradient - gives it nothing, takes back what the
  solid one gave, and the property trace says why. Following the accent's brush keeps nothing let go of.
  `{ObservableResource}` of a solid brush gives such a property its color too, rather than the brush.
