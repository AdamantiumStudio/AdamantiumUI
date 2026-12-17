### Fixed

- A control of code that can be unloaded - a game's plate, a plugin's control - kept that code loaded for good: the
  property system, a theme's matched styles, the class handlers of routed events and the animation channels remembered
  its type. What they know of such a type now goes with its code (`TypeCache<T>` of `Adamantium.Core`).
