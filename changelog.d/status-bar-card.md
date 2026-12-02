### Added

- A card over a status bar (`Classes="StatusBarCard"` on a popup's `Border`, `StatusBarCardPart` on what stands in it):
  solid in a floating pane's fill, a thin frame, the bar's own sizes - its type, buttons and fields 22 tall, a button's
  words in its middle - so a zoom's choices or a page to go to read as the bar's and not as a dialog. The print
  preview's zoom card takes it.

### Fixed

- A slider's handle narrower than the track's least thumb length - Graphite's bar - is laid out as long as it is drawn:
  it was given room as if it were 12 long, so the fill, which ends at the handle's middle, came out past it.
- The print dialog's pages-per-sheet card closes on a press outside it and once a row of either list is chosen, by a
  click or Enter; it stayed open until its tile was pressed again.
