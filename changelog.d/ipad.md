### Added

- iPad: an application runs on iPadOS 26 and later, built for `net11.0-ios` - its windows in the scene the user opens,
  drawn with Metal. Touches, a trackpad and a mouse, an attached keyboard and the one on the display, the pasteboard,
  the light or dark appearance, sound. The keyboard comes up once the user touches a field, not as a window
  opens; the window makes room for it and shows the field typed into. The first theme is that of macOS.
- The application's `Info.plist` needs a `UIApplicationSceneManifest` with a configuration, and
  `UIApplicationSupportsIndirectInputEvents`, without which a trackpad comes as a finger.
- `Adamantium.UI.Sandbox.IOS`: the sandbox for the iPad.
- `Configuration.AreWindowsPlacedBySystem` and `Configuration.IsApple`; `Platform.IOS`.
- The strip of a `TabControl` is scrolled by a finger, which selects the tab it taps.

### Fixed

- The strip of a `TabControl` scrolled the wrong way under two fingers moving sideways.
- Pages left behind held their memory: an element a style makes for each of its elements (`x:Shared="False"`), such as
  the menu of a text field, stayed when its element went, or the trigger that gave it no longer applied; the rows of a
  `PropertyGrid` stayed held by the object shown, a `PointPicker` by the list of its marks, and each picture made of a
  `DrawingImage` left its host behind. A command held something of every button it ever had.
- Two taps of a pen that goes out of range in between are a double tap.
- A tab carried along the strip stayed hanging out of its place when the system took the pointer that carried it, and
  another finger on it dropped it.
