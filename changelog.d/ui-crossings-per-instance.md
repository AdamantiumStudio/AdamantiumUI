### Fixed

- Two UI instances binding the same view model through a converter no longer write one cache from two threads: each
  instance's loop keeps the values its bindings converted (it used to be one table for the process, with no lock). A
  view bound before it joins an instance - a template's view gets its data before it is hosted - is served by the loop
  of the thread binding it; a conversion off every loop's thread is not cached.
- An element answers `VerifyAccess` and `CheckAccess` for its own instance's thread, not the application's; one in no
  instance's tree answers for any thread.
- Properties registered from two threads at once get ids of their own.
- A deferred content's background build waits only for the other builds of its instance, not of the process; one
  asked for by a presenter in no instance starts once the presenter joins one.

### Tests

- The test of two instances side by side shows one view model through a converter in both.
- Tabs laid out before they join an instance build their page in its background.
- Views bound before they join an instance, on a loop's thread, convert an item once.
