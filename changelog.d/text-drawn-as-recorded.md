### Fixed

- A wrapped text in a grid beside a field was drawn, for a few frames of a resize, wrapped to a width nobody gave
  it - over the field. The frame is drawn on another thread and read the layout as it was by then, in the middle of
  the next measure; it now draws the text as it was laid out when recorded.
