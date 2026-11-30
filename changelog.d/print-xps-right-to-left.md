### Fixed

- Text right to left - Hebrew, Arabic - printed on Windows came out as black blots through Microsoft Print to PDF:
  an XPS glyph run held its glyphs in reading order, each advancing nothing and moved to its place by an offset,
  which that driver does not keep, so they stacked in one place. A run is written left to right as it shows, each
  glyph advancing to the next.
