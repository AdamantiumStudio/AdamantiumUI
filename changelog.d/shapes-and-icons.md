### Fixed

- Fluent: a field typed into turned gray, as if it were off. `TextBox`, `PasswordBox`, the date and duration fields and the
  pickers show their focus by the frame alone.
- The ends of a line with miter corners came out wrong on a segment beside a corner: a concave end was cut short of its
  bottom, a pointed one had a notch at its shoulder.
- A speck stood in the middle of a filled `Ellipse` whose middle fell on a pixel's: a few pixels there let the background
  through.
- `QuadraticBezierCurve`, `CubicBezierCurve` and `BezierLine` told the layout no size, and vanished within a parent that
  clips. They take the room they are drawn in now, and `Stretch` fits them into it.
- `BezierLine` drew a quadratic curve whatever its `BezierType`.
- A `CombinedGeometry` whose `GeometryCombineMode` or operand changed was not drawn again.
- Bindings within a `Path`'s `Data` - a combine mode, an ellipse's radius - read nothing. They read the data of the path now,
  as those within a brush or a shadow do.
- An `IconPresenter` with no `Stroke` drew path data in no color. It is in the `Foreground` now, and outside a control that
  sets one, an icon's `CurrentColor` is the color of plain text.
