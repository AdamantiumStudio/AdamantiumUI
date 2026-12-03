### Fixed

- `WebView`'s print page takes the keyboard on its Back each time it is shown (`KeyboardNavigation.TakesFocusWhenShown`).
  Opened by Ctrl+P, it never did: Back was looked for once, before the page's template had made it, and the keyboard
  stayed on the view under the page - Esc did not close it.
- Esc closes `WebView`'s print page wherever the keyboard is in the view, also while the page is first laid out and has
  not taken the keyboard yet; an Esc then went to nothing.
- The sandbox's `PrintPage` scenario scrolls the options to the custom margins' boxes only once the boxes are laid out;
  scrolled before, now and then the options were not long enough yet and the boxes stayed out of sight.
