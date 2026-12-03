### Added

- `IRemoteUniverse.HostWentDown`: whether the host's process went without ending its universe - killed, or crashed - as
  against the universe stopped or let go of. Where the host's exit code is not known, as on Linux under a debugger, it
  is what tells a crash from an end.

### Fixed

- An application with one or two windows waited out every frame's present on its loop: the check whether only splash
  windows were left, made every cycle, took the lock a frame holds while it presents. On Wayland, where a present waits
  for the compositor, work posted to the loop kept waiting and the application seldom went idle. The check now reads a
  snapshot of the windows.
