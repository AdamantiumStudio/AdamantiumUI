### Fixed

- `ListBox`: letters typed at a list whose items an `ItemTemplate` draws find an item by the text its row shows, as in a
  `DropDown`. They went by the item's own string, or found nothing.
- Letters typed at a long list of templated items no longer hold the window up: one row is built for a letter, not one for
  each item.
