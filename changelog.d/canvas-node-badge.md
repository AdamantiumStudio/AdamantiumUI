### Added

- `ICanvasNode.Badge`: a short word at the far end of a graph node's strip, such as "×16".
- `NumericDefinition.SnapsToStep`: a property grid's number lands on whole steps.

### Fixed

- Page Up, Page Down and a scrub with Ctrl move a property grid's number by ten of its steps, not by 10 whatever the step.
- A wire let go over the empty canvas joins the new node at the first socket that takes it, where it was lost when the
  node's first socket was of another kind.
- A canvas's inspector leaves its values room enough for a number beside its buttons; in a narrow one the name gives way.
- The graph inspector's frame button says it draws a frame round what is selected, whatever frames the application offers.
