### Fixed

- **A text box's placeholder follows a theme's variant at once.** The box's presenter draws its text, placeholder and
  caret in the box's brushes. Only the inherited `Foreground` told it of a brush recolored in place, so after a variant
  switch the placeholder kept the old color until something else redrew the box, such as hovering it. The box now
  redraws its presenter whenever its own paint changes.
