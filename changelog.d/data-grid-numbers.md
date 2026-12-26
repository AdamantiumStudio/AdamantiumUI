### Fixed

- `TreeDataGrid`: as the row numbers grew by a digit, the rows shown already stayed where they were, out of line with the
  headers, and longer numbers were cut. With a column of a star's width the numbers made the table scroll sideways.
- `TreeDataGrid`: every other row was hardly told from the rest in the dark variants of Fluent and Graphite.
- `TreeDataGrid`: with a scroll bar beside the rows, as in Graphite, a column of a star's width left the table a little
  wider than its view, and it scrolled sideways.
- `RibbonSplitButton`: its body pressed while its menu was open ran the command and left the menu standing.
- `Ribbon.TabSetsSource`: a module switched on or off after the ribbon was shown changed nothing in the strip when its
  `RibbonTabSet.IsActive` was bound in markup.
