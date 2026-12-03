### Fixed

- A `{ResourceReference}` on a component that stands in the logical tree alone - a property grid's line - was looked up
  among the application's resources only, never among the view's: it waited for the visual tree, which such a component
  never joins, and a line's `ItemTemplate` taken from the view stayed empty. It is looked up again as the component joins
  its logical parent.
