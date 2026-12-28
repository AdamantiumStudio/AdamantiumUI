### Added

- An application changes the English phrases of the framework's own controls: `<Language Overrides="TextBoxStrings">` in
  a language file. In markup `{Localize TextBoxStrings.Paste}` stays the framework's table then, and the language server
  offers `Overrides` and the phrases of the overridden table.
