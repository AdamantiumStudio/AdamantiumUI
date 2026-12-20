### Added

- `UIApplication.RunOnce` runs one frame of the loop `Run` runs, on the tick of a host whose own loop drives the
  application from one thread: the first call starts the application as `Run` does, without a splash window; each call
  then handles the window system's waiting messages, the work posted between frames and the frame, by the
  application's own clock, the time between calls counted as waiting. The call that sees the application stopped ends
  the loop, as `Run`'s loop ends, so a host calls it while `IsRunning` and once more. A call from another thread is
  refused. It did nothing before.
- The sandbox runs driven by itself as a host through `RunOnce` when `ADAM_DRIVEN_BY_HOST=1`.
