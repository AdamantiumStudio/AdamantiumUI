### Added

- iPadOS: VoiceOver and Switch Control find their way in a window by the elements automation knows. They read names,
  values and state in order, press, step a slider, open and shut, show a context menu, scroll by three fingers and go
  back; a list goes on past the rows in sight, a table is read by cells with their headers, the text of a field by
  letters and words. An open menu, drop-down or modal dialog is all there is while it is open. Nothing is made until
  they ask.
- `IWindowLayersProvider`: the peer of a window tells which layer of it is in front - a menu, a drop-down, a modal
  overlay, the ribbon's full-window menu - and what is in a layer.
- Automation: a drop-down that a value is typed into gives the text of its box (`PatternId.Text`), and says it has the
  keyboard while the box does.

### Changed

- The button that opens the details of a grid's row has a name for screen readers.

### Fixed

- macOS: VoiceOver is told of the keyboard focus and of changes in a dialog shown inside a window.
- The preview of markup shows the rest of a view while something in it is mistyped or not written yet: a property
  (`Bacground`), a markup extension (`{Bindin A}`), a resource without a key (`{ThemeResource }`). The mistake is reported
  as before, but the preview used to fail with "Index was out of range" or "Object reference not set" and show nothing.
- The build names the assembly a prefix of the markup points to when it is not found, where it failed with an exception.
- Sandbox: a folder of the Trees page that cannot be read says so, where it seemed not to open. On an iPad the page
  shows the application's own folders, as iPadOS refuses it nearly all of the drive.
- A number box with its buttons over or under the number (`ButtonsPlacement="Top"` or `"Bottom"`) stands on the column of
  a tool bar down the side, as any other: it was a little wider than the column and folded into a button.
- A pane of a canvas that sticks to edges, carried along the bottom from one corner, stands in the other also when it is
  tall or lifted over the view bar; it used to jump to the middle of the side.
