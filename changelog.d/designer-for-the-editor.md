### Added

- The designer host takes the built assembly of a markup file's project and the assemblies it loads from a client that
  builds the project itself, draws a root that is no window on nothing, and finds the element a caret in the markup is
  in.
- The designer host answers with the type and the size of an element found, and with the place of the first error.
- The text of a `{UniverseBinding}` with no entity names what is bound in the designer, such as `{Current}`.

### Fixed

- A click in the designer led to the line an element stood on before an edit.
