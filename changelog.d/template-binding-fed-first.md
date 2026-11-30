### Fixed

- A list in a template whose choice its templated parent feeds by `{TemplateBinding}` - `SelectedValue="{TemplateBinding
  Margins}"` - stopped following the parent after its first value: the list answered that value with
  `SetCurrentValue` before the slot counted as fed, so its answer stood at `Binding` over the template's for good. The
  slot counts as fed before the first value is written. The print dialog's margins list showed "As in the document"
  for a document without margins of its own, or nothing, when the document came after the page showed.
- The print dialog's margins list keeps one collection: "As in the document" is put in before it is chosen and taken
  out after another is, rather than the list replaced under its choice.
