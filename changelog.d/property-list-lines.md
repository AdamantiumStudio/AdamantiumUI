### Added

- `ItemsDefinition.ShowItemHeadings`: off, an item gets no line of its name and button over its lines - a list whose item
  is one composite line names the item, folds it (its `IsExpanded` bound to the item) and carries its button itself.
- `ItemsDefinition.ShowOwnLine`: off, the list has no line of its own and its items stand where it would, as the lines of
  the section that holds it - a section that is the list.
- `PropertyValuesChangedEventArgs.ValueToWrite`: what the editor gave to be written, told already in `ValueChanging` -
  what the value names can be readied before the targets take it.
