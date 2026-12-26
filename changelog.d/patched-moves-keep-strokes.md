### Fixed

- A zoomed or dragged node's outlined icons trailed one step behind the rest of it whenever a text changed length in
  the same frame (a zoom readout, a counter): the patch handed its frame to the splice, which forgot the components the
  patch had already moved, so their separately drawn strokes stayed at last frame's place.
- A layout panel that grew where it stood while its container moved left what it held behind, when its resize was
  announced before the container's move.
