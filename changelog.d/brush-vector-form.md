### Added

- `Brush.PrintForm` says how a print puts a brush on paper: `Vector` (solid colors, linear and radial gradients, image
  and drawing brushes, ink and canvas arrows), `Picture` (drawn by the GPU alone: patterns, noise, fractals, conic and
  mesh gradients, nine-slice frames, visual brushes, and the velvet, metal and wood materials) or `None` (the canvas
  grid, the acrylic, mica and liquid glass materials that show what lies behind the window, `CurrentColor` outside a
  drawing). It is `Picture` unless a brush says otherwise, so a brush no print knows is printed as what it
  paints, never left out. A brush of one's own overrides it.
- The sandbox's Printing tab has a stand per subject, as the Brushes tab has: the document, the card, and each paint.
  A paint's stand edits the Brushes tab's own live brush and shows, beside it, the sample as the PDF writer put it,
  printed again as it is edited; "Print the sample…" prints it through the print dialog, to a printer or a PDF file.
- `Pen.PrintForm` says the same of a stroke: as its brush says, but a brush other than a solid color laid along the line
  is a `Picture`.

### Changed

- The print asks each brush and pen its `PrintForm` instead of keeping its own lists. The PDF and XPS writers ask a pen
  the same.

### Fixed

- An element painted with a `NineSliceBrush` was left out of a print. It is printed as a picture now.
- A drawing brush or drawing image whose drawing paints with a pattern, noise, a conic or mesh gradient or another fill
  the GPU alone draws printed without that fill. The element is printed as a picture now.
- A stroke with a gradient laid along its line (`PenBrushMapping.Along`) was left out of a print. The element is printed
  as a picture now.
- A group masked by a drawing that paints with such a fill was cut wrongly on paper. It is printed as a picture now.
- A drawing brush whose drawing paints with that same brush made the print replay it without end. It is printed as a
  picture now.
