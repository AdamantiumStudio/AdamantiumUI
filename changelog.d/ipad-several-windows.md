### Added

- iPad: a window with a size of its own that is smaller than the screen floats in the middle of the one it was opened
  over: it is carried by its caption, and things are dragged between the two. With nothing left under it, it fills the
  screen.
- iPad: any other window of an application is a window of iPadOS, which the user places beside the others, finds in the
  application switcher and closes there; `Window.Closing` can refuse, and the window is shown again. A window with an
  `Owner`, such as a dialog, is seen in the window it belongs to, and so is one that floats over it. It takes
  `UIApplicationSupportsMultipleScenes` in the application's `Info.plist`; without it all windows share one, as before.
- iPad: a modal window keeps the others from input.
