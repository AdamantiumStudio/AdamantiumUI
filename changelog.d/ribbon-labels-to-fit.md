### Added

- `Ribbon.LabelsToFit` (also `RibbonButton.LabelsToFit` and `RibbonToggleButton.LabelsToFit`): every label a ribbon
  command's label may change to. The command keeps the width of the widest of them, so a label that changes - Play,
  Pause, Resume - no longer makes it and the commands beside it jump. Every theme's command templates pass it on.
- `ContentPresenter.LabelsToFit`: other strings its string content may become. The presenter takes room for the
  largest of them, laid out as its label is (font, wrapping, lines).

### Changed

- A binding to a list of strings (`IReadOnlyList<string>`) is read again when the application's language changes, as
  one to a string is: a view model's computed labels follow the language.
