### Fixed

- A `TextBlock` that wraps to the width it is offered asks for its longest line, not all of it: a short phrase centered
  in a border is as wide as its words, and its border with it. It is laid out again to the slot it gets, so its lines
  break where they did and centered, right-aligned and right-to-left text is drawn inside it; stretched, it still takes
  its whole slot. Blocks in columns, exclusions or a shape, with a drop cap or broken a paragraph at a time keep their
  whole room.
