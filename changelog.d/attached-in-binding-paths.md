### Added

- A binding path takes an attached property, under its owner's name in parentheses:
  `{Binding (Validation.Error), ElementName=Name}` shows the error of a text box under it. It is read, followed and
  written like any other step, first, last or in the middle of a path, in `Binding`, `Self` and `Ancestor`.
