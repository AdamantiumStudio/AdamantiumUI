### Added

- The WebView prints its page through a print page of its own: Ctrl+P, `OpenPrintPageCommand` and the page's own
  `window.print()` open it in place of the page - the page laid out by the browser in its print style on the sheet
  chosen, laid out again when the paper, the way up or the margins change, beside the print dialog's options; Back and
  Esc close it. `PrintCommand` is run with the page's `PrintRequest` for the view model's print service, each job a
  copy of the page of its own; `PrintPlatform` gives the page its printers; `IsPrintPageOpen`, `PrintDocument`,
  `ClosePrintPageCommand`, `PrintFromPageCommand`. Without a `PrintCommand`, Ctrl+P goes on to the page. While the print
  page is open the page takes no input.
- `IPrintDocument.LayOutAsync`: a document laid out by waiting - a web page its browser prints - is laid out on the
  sheet before `Paginate`; the print dialog shows its sheets once laid out, keeping the ones shown meanwhile and calling
  off a layout no longer wanted, and the print service lays it out on the job's sheet before the printer or the file
  gets it. Nothing to wait for by default.
