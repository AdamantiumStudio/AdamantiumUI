### Fixed

- `DropDown`: what an item template shows is cut before the arrow, in all three themes. A template that gives its text no
  end of width, as a horizontal `StackPanel` does, was drawn over the arrow.
- A list edited in a table's cell fills the cell and has room for a whole line, in all three themes.
- Controls that start to be drawn together between two others are drawn in their own order. A list opened in a table's
  cell could show its badge without the arrows on it.
