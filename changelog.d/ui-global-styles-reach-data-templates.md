### Added

- `UiTemplate.CanOverride`: whether the global styles - the application's, the scene's - may style what a template
  builds. False by default: what a template builds stays its own, styled by the theme and the scopes within it, as
  before. Set true - `<DataTemplate CanOverride="True">`, or on a `ControlTemplate` - and every global style matching
  one of its elements, by type or by class, styles it, as the same element written outside a template.
  `IFundamentalUIComponent.TemplateCanOverride` says it of a built element.

### Fixed

- A template's own property written as plain text in markup - `CanOverride="True"` - is set on the template, compiled
  and loaded alike; such text was dropped. Text naming a type, or a property only a binding or an object sets, is still
  a hint and skipped.
- An items panel template no longer takes over the parts of a control its panel holds that applied its own template.

### Changed

- The sandbox's Resources tab shows it: the same text with the class a global style gives, written in the view, built by
  a data template, and built by one with `CanOverride="True"`; cycling the global accent re-colors the first and the
  last.
