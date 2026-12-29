### Added

- An application for an iPad can be compiled ahead of time (NativeAOT): `<PublishAot>true</PublishAot>` in its project,
  and `dotnet publish`. Its pages open in 20 to 40 % less time and it takes less memory. Such an application loads no
  assembly while it runs, so one that takes mods leaves it out. `Adamantium.UI.Sandbox.IOS` is compiled so.

### Changed

- The automation agent reads and writes its lines with code generated at build time, so it drives an application
  published trimmed or compiled ahead of time too. The lines are the same.
