### Fixed

- An element parked or collapsed in the same frame that it moved came back with no layout, or a stale one, and the
  frame verifier raised an alarm. Examples are a web view's surface on a tab switch and a tab header's busy indicator.
  The layout of what a frame takes out of the drawn set now stays dropped, and it is frozen again when the element
  comes back.
