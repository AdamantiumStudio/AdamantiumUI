### Added

- A window can take the whole of its screen: `WindowState.FullScreen` - the taskbar or menu bar, its frame and its title
  bar out of sight - and comes back as it was, where it was, maximized again where it had been. On Windows the frame is
  taken off and the window laid over its monitor; on macOS it is AppKit's own full screen, which the green button's full
  screen now reports as `FullScreen`, not `Maximized`; on Wayland the compositor's. Minimized over its screen, it comes
  back over it; a window made with it opens over its screen. Scenarios and `adam-auto` set it (`<Window Action="FullScreen"/>`, `window <selector> fullscreen`); UI
  Automation, which has no full screen, sees it as maximized.
