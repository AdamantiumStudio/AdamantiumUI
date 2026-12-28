### Added

- `dotnet new adamantium-ipad`, in Rider's list of project templates too: a project that puts an application on an iPad.
  It stands beside the application's own and starts the same application there. `--app` names the application,
  `--bundleId` its identifier at Apple.
- The files an application reads from beside itself go along to an iPad at the same paths. The SDK alone leaves out
  those whose kind it does not know, `.json`, `.txt` and `.md` among them.

### Changed

- An iPad application's build no longer names whole assemblies of packages that may not suit trimming (IL2104, IL3053).
  Its own projects are not trimmed, and compiled ahead of time they have their warnings shown one by one.

### Fixed

- The project templates make projects that build when the name is no namespace, such as `My-App`.
