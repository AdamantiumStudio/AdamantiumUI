### Added

- `LevelMeter` in `Adamantium.UI.Audio`: how loud a sound is, as a mixer's meter shows it. `Value` is the level in
  decibels (−60 to +6 unless set), given as often as it is measured; the bar rises to it at once and falls at 24 dB a
  second, green up to `WarningLevel`, yellow up to `ClipLevel`, red above, with the highest level held 1.5 s as a line.
  Up or across (`Orientation`); read by automation as a progress bar.
- `PianoKeyboard` in `Adamantium.UI.Audio`: a piano keyboard to play notes on, its keys from `LowestNote` to
  `HighestNote` (C3 to B5 unless set) as `PianoKey` controls the theme draws, laid out by `PianoKeyPanel`. A key
  pressed with the pointer sounds, harder the lower on the key, and dragging slides from key to key; `NotePressed` and
  `NoteReleased`, and `NotePressedCommand` and `NoteReleasedCommand`, tell of each note. `Press` and `Release` light a
  key for a note played from elsewhere; `MarkedNote` (the middle C) is marked with a dot. Each key is a button named
  by its note ("C#4") that automation holds down and lets go by toggling it.
- The sandbox's audio page has the keyboard, playing a tone of each note, and a meter of how loud the last note is.
