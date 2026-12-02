### Fixed

- An element printed with `ElementPrintDocument` took no notice of the print's scaling: "Fit to sheet" left a small one
  at its size in the sheet's corner. An element that takes a single sheet is now a page of its own size
  (`ElementPrintDocument.PageSize`), so the print scales it as for a PDF's page: fitted, by default, it is stretched to
  the sheet's width or height, whichever it reaches first, and turned a quarter where it is larger so; "Actual size"
  prints it at its size in the middle of the sheet, and a scale of one's own scales it. One that runs on over several
  sheets is laid on them as before.
