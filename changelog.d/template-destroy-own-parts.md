### Fixed

- **A theme swap kept the page that was shown.** A template taken down (`TemplateResult.Destroy`) now lets go of its own
  parts only. It used to clear the templated parent of everything under its root, including the window's content and
  the template parts of the controls in it. The window's template goes first on a swap, so a tab control in the
  window's content was cut off from its page host before it restyled. Its page (`x:KeepAlive`) was then parked under
  the old host, and the new template built the page again. A universe shown in that page got a second output, and the
  old one kept the scene's controls.
