### Fixed

- A text field lower than its line no longer moves the letters up and down as the caret goes along them:
  `ScrollViewer.BringIntoView` leaves the view where it is when what it is to show already fills it.
- A macOS text field is as high as the theme's other controls (`ControlHeight`, 28). It took Fluent's insets and came
  out higher, so in a row of a tree its line was cut.
