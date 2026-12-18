### Fixed

- Markup hot reload no longer logs "was not applied" when a loop takes longer than ten seconds to run the edit, such as
  a scene view not being drawn. The edit was taken and applied once the loop ran, so the error was false. The report now
  comes when the loop applies it.
