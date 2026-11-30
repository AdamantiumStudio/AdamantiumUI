### Added

- `SplitButton` selects many: with `SelectionMode` `Multiple` (`SplitButtonSelectionMode`; `None`, rows that act, is
  the default), a row picked - clicked, Space - is ticked or unticked, the list stays open and nothing runs; the body -
  a press, or Enter - applies what is ticked as `SelectedItems`, in the list's order, and runs `Command`.
  `SelectedItems` is settable and two-way: a view-model's own collection is written in place by the fewest changes,
  what it holds, or comes to hold, is ticked, and it is followed until the button is discarded; a collection that
  cannot take a row is left as it is, and the property trace says so. The ticks are kept between openings and through
  a move of the button; what is applied and not among the rows yet - a list being filled anew - is kept. The theme draws
  a check box before each row (`DropDownButtonItem.IsSelectable`, `IsSelected`) and ends the list with a reset -
  `ClearSelectionCommand`, every row unticked and applied as the body applies it, so only while the body can be
  pressed - which automation reaches after the rows; to automation a row that ticks is a toggle. Rows are told apart
  by their items' equality. The sandbox's Buttons page has a split button of formats.
