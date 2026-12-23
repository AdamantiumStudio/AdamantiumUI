### Added

- `WebView` on macOS takes a page's frames as Chromium drew them on the graphics card, without a copy through memory, when
  the application runs on Metal. On Vulkan they come through memory as before.
