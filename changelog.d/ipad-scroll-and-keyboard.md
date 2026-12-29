### Added

- The sandbox on an iPad plays its music on while another application is in front.

### Changed

- A flicked `ScrollViewer` and the strip of a `TabControl` coast three times as far, as the lists of iOS do:
  `InertiaFriction` is 2 by default, not 6.
- On an iPad the keyboard on the display no longer changes the size of a window. The window slides up together with the
  keyboard, and only as far as the entry typed into needs; an entry in sight moves nothing.

### Fixed

- On an iPad what two fingers threw on a trackpad stopped at once: it glides on now.
- On an iPad with a keyboard attached a window jumped up and down as the system's bar for that keyboard came and went.
- Content let go past an end with a slow throw back in is taken to the end by the spring, not by a long crawl.
