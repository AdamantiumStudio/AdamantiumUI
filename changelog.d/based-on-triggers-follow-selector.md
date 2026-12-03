### Fixed

- The triggers of a style's bases (`BasedOn`) follow the conditions of its selector (`TabControl[TabStripPlacement=Left]`),
  as its own triggers do: they fired on every element of the type before. The bases' setters still apply as the bases'
  own, whatever the conditions say.
