### Changed

- The print dialog's options are tiles, as Word's: a picture, what is chosen, and a line under it saying what that
  does. Copies, which pages, the sides, the order of copies, the orientation, the paper with its size, the margins and
  pages per sheet - the scale inside it - always show; one the printer offers a single choice of is shown faded. The
  printer's own (color, quality, paper source and type) show where it offers more than one; the printer tile says its
  state. One template for every theme (`Shared/PrintDialogStyleSet`), its pictures in `Shared/PrintIcons`.
- Copies a printer does not make are sent to it, each copy its sheets again, in order or each sheet together
  (`PrintSheets.SendsCopies`), no more than `PrintSettings.MostCopies`; the printer is then asked for one, and what its
  system says of its own copies does not change them. On both sides each copy starts on a sheet of paper of its own.
  A PDF file is one copy.
- Orientation is `PrintOrientation`: as in the document (each page its own way up, the default for a document with
  pages of its own), or every sheet portrait or landscape. Only the print changes, never the document.
- `PrintDialog.ShowsCopies`, `ShowsCollate` and `ShowsDuplex` are `CanChooseCopies`, `CanChooseCollate` and
  `CanChooseDuplex`; `ShowsPrinterState` and `ShowsOrientation` are gone.
- The sheets' preview goes to a sheet by its number: a box between the arrows takes the number typed, one past the last
  going to the last (`PrintDialog.SheetNumber` can be set).
- In place, the print page fills the room it is given down to a least size of its own, and below it scrolls whole
  instead of crowding its options over its sheets.

### Added

- `PrintOrientation`, `PrintSettings.SheetOrientation`, `PrintSettings.MostCopies`, `PrinterCapabilities.MakesCopies`,
  `PaperSize.WidthCentimeters`/`HeightCentimeters`/`WidthInches`/`HeightInches`, `PrintDialog.MeasuresInInches` and the
  dialog's choice lists for its tiles.
- `ScrollViewer.ViewportWidth` and `ViewportHeight`: the visible window's size, for a template to bind to.
