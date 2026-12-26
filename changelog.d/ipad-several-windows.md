### Added

- iPad: each window of an application is a window of iPadOS, which the user places beside the others, finds in the
  application switcher and closes there; `Window.Closing` can refuse, and the window is shown again. A window with an
  `Owner`, such as a dialog, is seen in the window it belongs to, and so is one that floats over it. It takes
  `UIApplicationSupportsMultipleScenes` in the application's `Info.plist`; without it all windows share one, as before.
