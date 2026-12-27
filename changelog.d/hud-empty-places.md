### Added

- `UIComponent.IsSelfHitTestVisible`: false lets the mouse through the element itself, while its children still take
  theirs - for a panel that only lays out controls over something else to be reached. `IsHitTestVisible` turns the
  children off too. The themes' `ContentControl` passes it to its template, so it works on a `View` and a `Hud`.

### Changed

- `SlidePanel` and the canvas's layers let the mouse through by `IsSelfHitTestVisible`, false for them by default.
