### Changed

- **One UI thread: the application's frame loop runs on the main thread.** It pumps the window system's messages, runs
  a frame, then waits for messages, posted work or the next frame's time, paced by the windows' refresh rates under
  `UpdateRate`. The separate loop thread is gone, and so is the hop between a window and its tree.
  - `IApplicationPlatform` gains `PumpPending()`, `WaitForMessages(TimeSpan)` and `Wake()`; `Run(token)` stays for the
    splash window alone. `BeginRunning()` and `EndRunning()` frame the application's loop.
  - `UIDispatcher(Action wakeThread)` ends the platform's wait as work is posted or a frame is asked for, and
    `IDispatcher.RunBetweenFrames()` runs the work waiting between frames.
  - Input reaches the trees by `Post`, between frames, not by `Invoke`.
- **Frames go on while a loop of the window system's own holds the thread** - a window moved or sized, a drag, a menu,
  a dialog, even one asked for within a frame, which then waits where it asked. `IApplicationPlatform.ModalLoopTick` is
  raised every `ModalLoopTickPeriod` meanwhile: a window timer only the system's own loops hand on, on Windows; a run
  loop timer in AppKit's tracking and modal panel modes, on macOS.
- **File dialogs answer as tasks.** `FileDialog.SaveAsync`, `OpenAsync`, `OpenManyAsync` and `OpenFolderAsync` take the
  place of `Save`, `Open`, `OpenMany` and `OpenFolder`, and `IFileDialogPlatform` is asynchronous the same way. Asked on
  the UI thread, the dialog runs at once and its task has ended when it returns - awaited or waited on, it never waits
  for the thread it holds. On Linux the portal's answer no longer holds the UI thread.
  - `WebFileDialogRequestedEventArgs.AnswerFromFileDialogAsync` and `WebDownloadRequestedEventArgs.SaveFromFileDialogAsync`
    take the place of `AnswerFromFileDialog` and `SaveFromFileDialog`.
  - `DrawingBoard.ExportSvgCommand` and `ImportSvgCommand` are `AdamantiumAsyncCommand`s.
- `IWindowSystem.AskAsync<T>(Func<T>)` answers a question on the window system's thread: at once when asked there,
  else queued to it.

### Fixed

- On macOS a WebView's engine waited 15 seconds for work it alone could run once the loop shared CEF's thread:
  `ChromiumThread` knows the window system's thread from the start.
