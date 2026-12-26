### Added

- `IWindow.SystemButtonsInset`: the room at the window's top corners the system takes for buttons of its own, which the
  caption of every theme goes on beside. On an iPad it follows the buttons iPadOS lays over a window smaller than the
  screen; a window without a caption begins below them.
- The sandbox's music on an iPad: its track, pause and the next one are on the lock screen and in the Control Center.
- On an iPad a tab torn off a docking area floats over the application as a window of its own size, which is carried by
  its caption or its tab, with a finger, a mouse or a trackpad, and docks back.
- On an iPad and on a page a tab torn off by `TabTearOffBehavior` floats the same way, and can be carried back into a
  strip; it opened over all there is.

### Changed

- With none of its windows in sight, an application no longer runs a frame 60 times a second for what never ends by
  itself, such as a player's position: playing in the background on an iPad takes half the processor time.
