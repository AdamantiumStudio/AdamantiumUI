### Fixed

- A page that moved in the frame it was parked, such as a web view's surface on a tab switch, came back with an element
  above it that had no layout, and the frame verifier raised an alarm. The renderer now keeps the layout that the same
  frame froze again.
