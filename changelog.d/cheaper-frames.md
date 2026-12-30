### Changed

- A window that hosts a scene is drawn again only once the card has finished the scene's new frame. It was drawn at every
  refresh of the screen while the frame was in work, for nothing, and took the card's time from the scene.
