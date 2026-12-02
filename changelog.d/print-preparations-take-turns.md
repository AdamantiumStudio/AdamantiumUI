### Fixed

- Printing an element with a shadow or another picture from the print dialog could hang the application: the
  dialog's preview, at the screen's resolution, and the job, at the printer's, made the element's pictures at once
  and called each other's off without end. `ElementPrintDocument.PrepareAsync` now makes the pictures at the finest
  resolution asked: a coarser making under way is let finish first, and pictures already made finer serve a coarser
  print as they are, so the preview no longer puts its own over the job's.
- The sandbox's `PrintElement` scenario chooses the Card stand, where the card is printed since the printing tab has a
  stand per subject, and reads the outcome there.
