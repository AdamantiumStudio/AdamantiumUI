### Fixed

- A `{ResourceReference}` on a plain object - a template selector, a converter - is answered in the instance of the
  element it is written under, at that element: at once when the element is in an instance, otherwise as it joins one,
  once the resources its view declares are given. It was looked for at once in the instance of the loop working on the
  building thread: a window built before the application's loop runs got nothing - the editor's quick-access bar lost
  its templates - and one built on the loop missed the resources its own view declares.

### Removed

- `ResourceResolver.ResolveNow`, replaced by `ResourceResolver.ResolveOnPlainObject`.
