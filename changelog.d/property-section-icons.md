### Added

- `PropertySection.Icon`: what a section's header shows before its title - a picture or path data, drawn by the theme
  as `IconPresenter` draws it, or anything its `IconTemplateSelector` draws. `HasIcon` says whether there is one; a header
  without one gives it no room. Fluent, Graphite and macOS draw it.
- `PropertyGrid.SectionIcons` (`IPropertySectionIcons`): gives every section shown its icon by the object it shows -
  written sections and sections the grid makes alike - so an application can mark each section by what it is.
