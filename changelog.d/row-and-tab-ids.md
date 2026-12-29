### Added

- A `PropertyRow` has an automation id: the one written on its line with `AutomationProperties.AutomationId`, else the
  path the line is bound by - `Binding="{Binding Radius}"` gives `Radius`. A `RibbonTabHeader` has its tab's id, or its
  tab's name. A scenario finds a property or a ribbon tab by it whatever the language says.
