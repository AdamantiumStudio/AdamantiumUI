### Added

- `NumericUpDown.IsExact` and `ExactValue`: the number is a decimal kept as invariant text, every digit of it - a
  position far out to the nanometre - shown, typed, stepped, snapped and clamped without a double's rounding; `Value`
  follows as the nearest double.
- `NumericDefinition.IsExact`: a property grid row edits such a text number with an exact box.

### Changed

- A 3D root turned with its entity takes the entity's turn from the engine's world pose, its exact position kept apart,
  instead of an absolute world matrix.
