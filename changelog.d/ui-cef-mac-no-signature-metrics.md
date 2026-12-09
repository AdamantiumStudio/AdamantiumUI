### Fixed

- On macOS an application showing web pages run by the dotnet host - the sandbox from its build folder - was brought
  down three minutes after its start: Chromium measures, for Google's statistics, whether the process is signed as its
  bundle is, and CHECKs that there is a bundle Info.plist to compare with. That measure is turned off.
