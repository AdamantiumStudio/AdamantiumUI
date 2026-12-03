### Fixed

- A literal on an attached property in a template (`<Border Canvas.Bottom="26"/>` in a `ControlTemplate` or
  `DataTemplate`) is cast to the property's type. It was stored as an `int`, and `Canvas.GetBottom` threw reading it as a
  `double` the first time the element was arranged.
