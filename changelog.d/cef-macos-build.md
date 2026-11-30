### Added

- CEF for macOS on Apple silicon, built by us like the Windows and Linux ones: `native/cef-build/build-mac.sh` builds
  it with the proprietary codecs (H.264, AAC) in a component FFmpeg kept apart, `ffmpeg-without-codecs-mac.sh` makes
  the free FFmpeg the release archive carries, and `fetch-cef` stages `cef-156.0.26-2-macosarm64`.

### Changed

- `WebView` reaches CEF through one channel (`System.Threading.Channels`), and CEF lives on a thread of its own: on
  macOS AppKit's main thread, the only one Chromium takes there; on Windows and Linux a thread started for it. The UI
  loop no longer runs CEF's work between its frames: what a page tells the view comes back to the loop in order, and
  the loop waits for CEF only while it starts, shuts down or the graphics device is lost.
- `WebViewEngine.GetComponentStatus` is now `GetComponentStatusAsync`, answered on CEF's thread.
- `WebView.FramePath` is set once the page's surfaces are shown: the path is chosen with the device on CEF's thread.

### Fixed

- `WebView` on macOS did not start: CEF was not told where its framework and resources are, and stopped in ICU.
- Quitting an application on macOS while its UI loop still needed the main thread (a `WebView` shutting CEF down)
  waited 15 s and left that work undone: the main thread now does what it is asked until the loop has ended
  (`IApplicationPlatform.WaitAnswering`).
- `WebView` on macOS took ⌘ for Ctrl: the Control role now reaches the page as Command there, and ⌘A, ⌘C, ⌘X, ⌘V,
  ⌘Z and ⇧⌘Z select, copy, cut, paste, undo and redo in the page, which Chromium off screen leaves to the application.
- `WebView` on macOS ignored Backspace, Delete, the arrows, Home, End and the other keys that type nothing: CEF took
  them for modifiers, given no Mac key code and no character. They now come with both, as a Mac's own events do.
- `KeyPressInfo.PhysicalKey` on macOS lacked the HID usage page the other platforms give (`MacOSKeys.TryFromHidUsage`
  is new).
- `WebView`'s saved site permissions and the permission requests a page waits on are no longer read and changed from
  two threads at once.
- Automation keeps Chromium's secrets in a folder of its own only for a run with data of its own (`FreshData`): a run on
  the user's profile no longer seals its cookies with a key the user's next run cannot open.
- Tests and automation runs on macOS and Linux keep Chromium's saved passwords in a folder of their own instead of the
  system keychain, so no keychain password prompt comes up over the user's screen
  (`ApplicationData.SecretsInFolderVariable`). An application run as usual keeps the system keychain.
- `WebView` on macOS could hang for good while CEF started: the macOS build keeps the system's malloc, as CEF's Linux
  build does, instead of Chromium's PartitionAlloc, whose swap of the process's allocator broke .NET's frees.
