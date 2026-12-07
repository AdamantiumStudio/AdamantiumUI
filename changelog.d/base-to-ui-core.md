### Changed

- The base of the controls moved from `Adamantium.UI.Controls` to `Adamantium.UI.Core`, in its namespaces
  (`Adamantium.UI.Core.Controls`, `.Automation`, `.Text`): `UIComponent`, `ObservableUIComponent`,
  `MeasurableUIComponent`, `InputUIComponent`, `TemplatedUIComponent`, `Control`, `ContentControl` and
  `ContentPresenter`, with what they stand on - parked visuals, content transitions, their automation peers,
  `PlacementMode`, `ContextMenuOpeningEventArgs` and the interfaces they reach the controls through (`IContextMenu`,
  `IScrollViewer`, `ITextBlock`, `IFocusRingHost`). Markup that names one of these types by an explicit
  `assembly=Adamantium.UI.Controls` prefix names it without the prefix instead: the default namespace covers both
  assemblies.
- Controls read a content control's content and templates through `IContentControl`, which has `ContentTemplate` and
  `ContentTemplateSelector` now.
