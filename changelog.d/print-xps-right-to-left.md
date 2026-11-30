### Fixed

- Text right to left - Hebrew, Arabic - printed on Windows came out as black blots through Microsoft Print to PDF:
  an XPS glyph run held its glyphs in reading order, each advancing nothing and moved to its place by an offset,
  which that driver does not keep, so they stacked in one place. A run is written left to right as it shows, each
  glyph advancing to the next.
- A landscape page printed on an upright sheet through Microsoft Print to PDF came out cut to the sheet's width: the
  XPS clip was a shape with a transform of its own, which that driver drops. Clips are written where they lie on the
  sheet.
