### Changed

- Pages of their own size printed one to a sheet - a PDF's pages, a text document's sections - each go on the paper
  their own way up, as Word prints a section on its side: a page lying across prints on the paper turned to landscape
  instead of turned a quarter onto a sheet standing up. A PDF file gets a page of that size; on Windows the turned sheet
  carries a page print ticket of the paper turned, so the driver feeds it so. The print dialog's preview shows each
  sheet that way, and the Orientation row is hidden while it decides nothing. Several pages to a sheet keep the way
  chosen.

### Added

- `IPrintDocument.SheetOf(int, PrintPage)`: the sheet a page is printed on; `PrintSheets.FollowsPagesWayUp` and
  `PrintDialog.ShowsOrientation`.
- `PdfPrintFile.SaveAsync` takes an `IProgress<PrintProgress>`, told of each page once written.
