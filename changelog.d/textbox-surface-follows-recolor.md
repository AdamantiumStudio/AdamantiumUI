### Fixed

- **A text box's placeholder follows a theme's variant at once.** The box's presenter draws its text, placeholder and
  caret in the box's brushes. Only the inherited `Foreground` told it of a brush recolored in place, so after a variant
  switch the placeholder stayed in the old color until something else redrew the box, such as hovering it. The box now
  redraws its presenter when the placeholder's, the caret's or the selection's brush recolors.
