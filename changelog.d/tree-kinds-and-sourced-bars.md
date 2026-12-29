### Changed

- `DockingArea.DividerThickness` is a property to bind and style (`DividerThicknessProperty`): changed, it reaches the
  panes already standing and the windows torn out of the area.
- `TreeView.SelectedItem` binds two-way by default, as the one of a list or of tabs: a row picked reaches the model
  without `Mode=TwoWay`.

### Fixed

- A `TreeView` with an `ItemTemplateSelector` - a `DataTemplateSet` of one template for each kind of node - showed its
  roots alone: each node's children are now those its own `HierarchicalDataTemplate` names.
- A `TreeView` whose `ItemContainerStyle` sets `IsExpanded` to true, bound to nothing, came with every branch shut.
- A `TreeView` row whose node says it is open, shown with no children yet, stayed shut as it was given its first one.
- A `TabControl` or a dock of panes with a pinned tab open, standing in a row of its own, could lay its strip out over
  and over: the strip panned to a tab that is not on it.
- The buttons in the title of a `PropertySection` stood at its top, cut by it in Graphite: they are centered.
- A tab scrolled to at the end of its strip stood under the fade of the edge: it is shown clear of it.
- Text in a layer - tabs under the fade, a masked or a rasterized element - could stay without some of its letters: the
  layer held its texture as finished before the last of them reached it.
- A tab closed with the keyboard on it, or on its page, left the keyboard nowhere, and the keys of the `TabControl`
  silent: the tab chosen in its place has it.
- A `ToolBarTray` made from data failed as it was let go of, when its bars took their commands from an `ItemsSource`.
