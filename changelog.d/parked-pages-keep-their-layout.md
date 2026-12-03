### Fixed

- A page that moved in the frame it was parked, such as a web view's surface on a tab switch, came back with an element
  above it that had no layout, and the frame verifier raised an alarm. The layout of what a frame takes out of the drawn
  set now stays dropped, and it is frozen again when the page comes back.
