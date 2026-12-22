### Added

- An application runs as a page in a browser, drawn with WebGPU: its project is a `Microsoft.NET.Sdk.WebAssembly` one for
  `net11.0-browser`, and the entry point made from its blueprint waits for `UIApplication.RunAsync()`, new, instead of
  calling `Run()`. A window is a canvas in the element the page marks with `data-adamantium-window` - the window's type
  as its value, or nothing for any window - and over the whole page without one. The page sizes it, at the density of
  its screen; it has no caption and no outline of its own there. The page's clipboard and appearance do not reach the
  application yet.
- The mouse, the wheel, fingers, pens and the keyboard work in a window on a page, with the user's layout, input methods
  and the keyboard of a phone. What no element takes is the page's: a wheel at the end of a list and a finger beside one
  scroll the page, Tab past the last element goes on to what follows the window. On Apple's systems Command is Control.
- `KeyboardNavigation.MoveInto` takes a direction: backwards it goes to the last place inside.
- A page brings its fonts along, as a browser hands out none: Inter, in the package, and those the project names as
  `AdamantiumPageFont`. `AdamantiumInterFont=false` leaves Inter out.
- `Adamantium.UI.Sandbox.Browser`, such a page to try: `dotnet run` serves it and says where.

### Changed

- `Adamantium.UI.FX` is built for `net11.0-browser` too, with WGSL shaders in place of the SPIR-V ones, a fifth of the
  size. `Includes/TargetModel.fxh` is the engine's now, in `Adamantium.FX`.
- The Fluent, Graphite and macOS themes draw no outline round a window with `ShowWindowBorder=false`.
- Tab does not leave a container whose `KeyboardNavigation.TabNavigation` is `Contained`; the mode was read for the
  arrows alone.

### Fixed

- After the graphics device was lost and made again, a window in which nothing changed stayed empty until something did.
