### Fixed

- A part of a window with a `ThemeContext.Theme` of its own takes that theme's sizes and icons, not only its colors.
  Graphite inside an application in Fluent had no check boxes and no toggle switches.
- After such a part changes its theme or variant, triggers still change what the control's template took from the theme:
  the thumb of a switch that is on was drawn in the text color.
