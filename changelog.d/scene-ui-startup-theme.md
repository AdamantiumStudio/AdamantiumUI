### Added

- `UniverseUI.StartupTheme`, `StartupThemeName` and `StartupThemeVariant`: the theme a scene's UI starts on is told
  before it starts, as an application's is (`new UniverseUI { StartupThemeName = "Graphite" }`). It is worn as the
  instance starts - its first frame - as its first theme, not swapped to, whatever order they were told in. A name wins
  over a type, and a name no theme has gives way to it; told nothing, it starts on the application's theme as before.
  Once started they are refused: the theme changes by its own command.
- `IThemeManager.FollowsSystem`: whether the variant follows the system's appearance (`ThemeVariant.System`).

### Changed

- A scene's UI no longer wears a theme before it starts: `UniverseUI.ThemeManager.CurrentTheme` is null until its first
  frame.
