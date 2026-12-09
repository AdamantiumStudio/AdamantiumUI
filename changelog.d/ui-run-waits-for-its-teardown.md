### Fixed

- `UIApplication.Run` returns only once `ShutDown`'s teardown is over, whichever thread it ran on: called from another
  thread, it went on freeing the GPU device while the process, already returned from `Run`, exited under it - the
  application aborted on its way out, in the Vulkan layers' code their exit had already taken down.
