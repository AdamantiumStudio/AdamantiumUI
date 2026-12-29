### Fixed

- AUML: a markup extension of your own takes an argument without a name, `{local:Twice 21}`, into its property marked
  `[DefaultProperty]`. The generated code did not compile.
