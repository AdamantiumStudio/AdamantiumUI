### Added

- `DragDrop.TargetOf(hit)`: the drop target a drag over an element is offered to - the nearest element at or above it
  that allows the drop. A handler on an outer element tells a drag over itself from one over a target inside it by it.

### Removed

- **Breaking:** `FundamentalUIComponent.AllowDrop` and `IUIComponent.AllowDrop`. Nothing read them - a drag is offered by
  `DragDrop.AllowDrop` - and a property of the same name, on by default where the real one is off, was easy to write in
  its place: an element marked through it never became a drop target.

### Fixed

- `TreeView` draws and styles each level as its `HierarchicalDataTemplate` says: the template's own `ItemTemplate` and
  `ItemContainerStyle` are what its children's rows take, as a nested tree (`MenuItem`) already read them; before, every
  row of the flat tree took the root's template and style. A recycled row is reused only for a row of a level styled
  alike.
