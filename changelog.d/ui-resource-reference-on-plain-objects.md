### Fixed

- A `{ResourceReference}` on a plain object - a template selector, a converter - built where no loop of an instance runs,
  as a window opened before the application's loop does, is answered once the element it is written under joins its
  tree; it was left empty, and the editor's quick-access bar lost its templates.

### Removed

- `ResourceResolver.ResolveNow`, replaced by `ResourceResolver.ResolveOnPlainObject`.
