### Fixed

- Radio buttons with a `GroupName` in an `ItemTemplate` did not clear each other, and every row of the list could be chosen
  at once. The rows of a list now share the group; a group named in a control's template is still that one control's.
- A chosen `RadioButton` with the `Toggle` or `PagerPage` look had black text on the accent color in the light Fluent and
  macOS themes. It now has the text color of a checked `ToggleButton`.
- `ProgressBar.IsIndeterminate` changed nothing to be seen in any theme. The bar now runs a piece along its track, across
  or up, until the amount is known, and then shows the value of that moment.
- A picture bigger than its place was squeezed into it with `Stretch="None"`; an `Image` and an `ImageBrush` now draw it at
  its own size, cut at the edge. A `DrawingImage` was squeezed so with `UniformToFill` too.
- An `Image` with `Stretch="UniformToFill"` or `None` took the room of the whole picture, past its `Width` and `Height`,
  and pushed its neighbors away.
- A binding or a `{ResourceReference}` written inside an `<Aura>` or a `<Shadow>` did nothing and said nothing: the glow
  stayed as it was by default. Both now read the data and the resources of the element wearing them, as a brush does.
- The rows of a list stayed as low as they were while a picture in them was loading. A virtualized `StackPanel` now follows
  the row it takes the height from, and a `WrapPanel` grows its cells to an item that got bigger.
