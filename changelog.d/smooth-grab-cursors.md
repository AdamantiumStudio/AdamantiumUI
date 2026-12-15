### Changed

- The open and closed hand cursors on Windows (`Cursors.Grab`, `Cursors.Grabbing`) are redrawn: an outlined hand with
  the fingers apart, in six sizes from 32 to 128 pixels. Windows takes the size that fits the display's scale instead of
  stretching a single 32-pixel picture, which was blurry at 150% and above.
