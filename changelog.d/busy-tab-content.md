### Added

- `TabItem.IsBusy`: while the tab is selected, its page is covered with a shade and a busy indicator and is disabled,
  while the tab strip stays usable. `TabControl.IsSelectedTabBusy` tells the theme. All three themes cover the page of
  a tab control, a document group and a tool group (its revealed flyout included).
- `IDockablePane.PaneIsBusy`: a docking region keeps a pane's `IsBusy` from its view model, as it does the title.

### Fixed

- `UniverseService.CreateUniverseAsync` cancelled while the universe was being made no longer leaks it. The universe is
  retired and shut down with the others, rather than left running with no one to remove it.
