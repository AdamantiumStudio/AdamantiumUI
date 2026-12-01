### Fixed

- The print dialog showed and hid its rows - "asking the printer", the PDF file's raster row, the paper types - from
  the thread pumping the system's messages, while the loop laid out and recorded the dialog's frame: now and then a
  frame drew rows the tree had already hidden. Its view now sets the dialog up on the loop thread, where the answers to
  its questions come back.

### Added

- `LoopSignal.RunOnLoop(Action)`: runs work at once on the loop thread, or posts it there from any other thread.
