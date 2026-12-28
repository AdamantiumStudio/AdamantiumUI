### Fixed

- `ViewLocator` gave two view models of one name in different namespaces the same view, the first of that name in the
  assembly. Each now gets the view whose namespace is nearest to its own.
