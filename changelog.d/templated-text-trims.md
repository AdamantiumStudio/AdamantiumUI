### Changed

- `TextTrimming` is inherited, as the font's properties are: it is `UIComponent`'s now, not `TextBlock`'s and
  `ContentPresenter`'s each. A presenter that cuts its text - a drop-down's header - cuts what its template shows as
  well as the label it makes for a string: an item shown through the list's item template no longer runs over the
  header's button.
