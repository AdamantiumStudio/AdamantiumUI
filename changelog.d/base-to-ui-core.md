### Changed

- The base of the controls - `UIComponent` through `Control`, with `ContentControl` and `ContentPresenter` - comes from
  the engine's `Adamantium.UI.Core`, in its namespaces (`Adamantium.UI.Core.Controls`, `.Automation`, `.Text`). Markup
  that names one of these types by an explicit
  `assembly=Adamantium.UI.Controls` prefix names it without the prefix instead: the default namespace covers both
  assemblies.
- Controls read a content control's content and templates through `IContentControl`.
