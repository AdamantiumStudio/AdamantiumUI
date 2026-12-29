### Fixed

- A `TabControl` whose tabs are data showed the chosen item's text instead of its page when `ContentTemplate` (or
  `ContentTemplateSelector`) arrived after the first tab was chosen - set by a style applied once the bound tabs had
  arrived. The page shown now follows a template set later, the control's and the chosen `TabItem`'s own alike.
