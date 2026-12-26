### Added

- `SliderDefinition`: a property grid's number picked by eye, over the whole of its line - its name and value above a
  rail with a handle, and words under the rail. The rail takes a brush of its own, and a converter words the value.
- `Slider.IsInteracting` and `InteractionEnded`: whether the value is still being moved, and when it settles; `IsFilled`
  leaves the rail unfilled. The rail is painted with the slider's `Background`.
