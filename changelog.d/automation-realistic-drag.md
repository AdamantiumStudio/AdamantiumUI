### Changed

- An automation `Drag` is made as a hand makes it: the press, each move and the release come on the loop a frame apart,
  with a short rest after the press and before the release. They all came at once, so code that follows the pointer frame
  by frame, such as a universe's tools, saw the button let go before the pointer moved.
