### Fixed

- **Tooltips are each popup host's.** One tooltip card and one waiting tip served the whole process: a tip coming up in
  one window took down another window's, and a scene plate's controls, on the universe's thread, shared the card with
  the application's windows on theirs. Each window and each plate (`IPopupHost`) now keeps its own card and its own
  wait in its `PopupLayer`; a plate's tip shows in the plate's plane and goes as the pointer leaves the control.
  `ToolTipService` keeps the attached properties and `RefreshToolTipRegions`; it holds no state.
