### Fixed

- A style whose selector tests the element's properties (`TabControl[TabStripPlacement=Left]`) applies its triggers only
  while the test holds, as it already did its setters. Its triggers fired on every element of the type before: a trigger
  of one look of a control fired in its other looks too.
