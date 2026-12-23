### Added

- A window in a browser follows the CSS `zoom` of its place or canvas: everything in it grows, its popups and tooltips
  too, and the pointer, the wheel and an input method's caret land where the window shows them.
- `UIContextLoop.RunAsTheLoop` (`Adamantium.UI.Core`) runs work as the loop of a UI context on a thread that runs other
  work too.

### Fixed

- In a browser the page's frames and input lost the UI thread's synchronization context. The icons of a theme went blank
  once the theme was changed, and what followed an `await` in a command could run outside the dispatcher.
- A `HeadlessApplication` drew no icons of its theme on a thread without its synchronization context.
