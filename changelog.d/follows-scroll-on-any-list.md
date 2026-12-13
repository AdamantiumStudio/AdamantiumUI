### Changed

- `FollowsScroll` moved from `ListBox` to `ItemsControl`, so a `TreeView` can keep its end in view as it grows too. A
  list whose scroll viewer is not named `PART_ScrollHost` in its template overrides `ScrollHost`.
- A `TreeView` row whose container has `Focusable="False"` is no longer selected by the arrow keys, Home, End or a
  click. What the row holds, such as a text box, still works.
