### Fixed

- `PropertyDefinition.WriteValue` to a target on another thread was lost when the target still held that value while an
  earlier write waited there: an edit undone at once came back.
