### Fixed

- A closed drop-down's items were named for automation by their text in code - an enum's `Mask` where the list shows
  "Cut out". An item is now named by what its `ItemTemplate`'s first text would show, so a scenario selects it by what a
  person sees. A name read from a binding takes the binding's `StringFormat`, as the element's text does.
