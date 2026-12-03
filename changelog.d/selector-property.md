### Changed

- Breaking: `ChoiceProperty` is renamed `SelectorProperty`, and `SegmentedChoiceProperty` is renamed
  `SegmentedSelectorProperty`.

### Added

- `SelectorProperty.ItemTemplate`: what the drop-down shows of each choice, and how a read-only line shows its value
  when the value is the choice itself. With `EnumType`, it names an enum's values in the application's language and
  follows a change of language: `{Localize Strings, Key={Binding StringFormat='Alpha{0}'}}`. It was on
  `SegmentedSelectorProperty` alone.
