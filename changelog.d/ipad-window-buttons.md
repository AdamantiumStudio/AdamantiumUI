### Added

- `IWindow.SystemButtonsInset`: the room at the window's top corners the system takes for buttons of its own, which the
  caption of every theme goes on beside. On an iPad it follows the buttons iPadOS lays over a window smaller than the
  screen; a window without a caption begins below them.
- The sandbox's music on an iPad: its track, pause and the next one are on the lock screen and in the Control Center.

### Changed

- With none of its windows in sight, an application no longer runs a frame 60 times a second for what never ends by
  itself, such as a player's position: playing in the background on an iPad takes half the processor time.
