### Changed

- What answers later goes to the UI instance that asked, on its loop, not to the application's: a picture read again
  (`BitmapImage`) is applied on the loop that asked for it, a textured brush repaints there, an animated `Image` starts
  playing on its own loop, an off-screen picture of an element (`VisualRenderer`) answers the instance of that element,
  a visual brush and a drawing are baked on the loop of the instance they are shown in, and a canvas graph pumps on the
  loop it was built on.
- Markup hot reload applies a save to each live instance on the loop of the UI instance it is in, and restyles that
  instance's theme; an updated application's code re-measures the trees of every UI instance, each on its own loop.
- The resources of a UI instance can be read by a background build of its views while its loop changes them, and
  `ViewLocator` can be asked by every instance at once.
