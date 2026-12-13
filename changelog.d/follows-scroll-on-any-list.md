### Changed

- `FollowsScroll` moved from `ListBox` to `ItemsControl`, so a `TreeView` can keep its end in view as it grows too. A
  list whose scroll viewer is not named `PART_ScrollHost` in its template overrides `ScrollHost`.
