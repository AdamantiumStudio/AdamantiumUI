### Fixed

- A style's `BasedOn` takes classes too: `BasedOn="Button.Accent"` is all that a `Button` of the class `Accent` wears. The
  class was passed over without a word before, and the base was a plain `Button`.
- `BasedOn` in a style of a view or of the application finds the view's and the application's own styles, not the theme's
  alone.
- A style's `Selector` takes a type or a class together with an id: `Button#Launch`, `Button#Launch.Accent`. Such a style
  matched nothing before.
- An ancestor, an id or a condition in `BasedOn` throws; an id and a condition were passed over.
