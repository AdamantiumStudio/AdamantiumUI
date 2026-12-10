### Fixed

- A `TextBlock` that trims and does not wrap asks for its whole line: from its start to the right edge of its ink. Before,
  it asked for its ink's width, which leaves out the first letter's left side bearing. Given that width, a label could be
  cut short, or drawn a little past its room.
- A trimmed label whose last word does not fit ends in an ellipsis inside its room, as a property grid's composite row
  "Smooth · 60 m" in a narrow name column. Before, it was drawn whole, across the column's edge. The fix is in the
  engine's text layout.
