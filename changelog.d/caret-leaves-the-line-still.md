### Fixed

- A text field lower than its line no longer moves the letters up and down as the caret goes along them. A field of one
  line does not scroll across it at all, by the wheel either, which is left to what the field is in; a line higher than
  the field is cut above and below alike.
- `ScrollViewer.BringIntoView` leaves the view where it is when what it is to show already fills it: it went from one
  edge to the other at every call.
- A macOS text field is as high as the theme's other controls (`ControlHeight`, 28). It took Fluent's insets and came
  out higher, so in a row of a tree its line was cut.
