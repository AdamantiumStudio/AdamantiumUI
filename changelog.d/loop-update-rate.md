### Changed

- **`UpdateRate` is the loop's rate, not its ceiling.** A rate above 0 is kept exactly, idle or not; 0 - the default now,
  `IUIApplication.DefaultUpdateRate` - follows the fastest shown window's screen, no slower than 60, and sleeps while
  nothing changes, as the loop did below its ceiling of 120 before.

### Added

- `UnlimitedUpdateRate` on `IUIApplication` and `UIApplication`: the loop updates without waiting at all, to measure what
  an update costs. The windows' drawing keeps its own `UnlimitedRefreshRate`.
