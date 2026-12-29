### Added

- `Adamantium.UI.Sandbox.Browser` is the whole sandbox as a page: the desktop's own application, every tab but those of
  Chromium and the engine's scenes, which a page cannot show yet. `dotnet run` serves it at
  http://localhost:5210. Published with `-p:RunAOTCompilation=true` it starts several times as fast, in about
  six seconds, and takes about nine minutes to build.
- The page shows how much of the application has come and that it is starting, and says so when the browser has no
  WebGPU, finds no graphics card for it or the application fails to start.
- A page carries files along: those its project names as `AdamantiumPageFile` lie beside the application once it starts,
  at their `TargetPath`, where a program finds its own on the desktop.

- `ParticleView` works on a page.

### Changed

- A window on a page shows its caption when it holds something of the application's - window commands or leading
  content - and when it lies over the whole page without being the application's main one, with a button to close it
  then. It cannot be minimized or maximized there. `UseCustomChrome` set by the window's author is left as it is.

### Fixed

- A picture of a control asked for in the background - `VisualBrush`, `IVisualRenderer.RequestSnapshot` - is made in a
  browser too; `IVisualRenderer.Render`, which hands one over at once, says there that it cannot: `RequestRender` does.
- A PDF page that clips by text whose font has no program to draw it, as a standard font the system lacks, was covered
  by what the text was to cut out: such a clip lets nothing through now.
- A see-through line that crosses or bends over itself was darker in a browser wherever two pieces of it overlapped: the
  depth its pieces are laid down as one by went out as a color, and the window drew in a range of depth from 0 to 0,
  which Vulkan's drivers were found to overlook.
