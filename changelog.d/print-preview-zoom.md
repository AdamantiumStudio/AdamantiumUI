### Added

- The print dialog's sheets preview zooms: the wheel, a pinch, −/+, a slider and a percent field; 100% is the sheet as
  large as it prints, and "Whole sheet" fits it again. The sheet shows whole to begin with and stays whole as the
  dialog changes size, until it is zoomed. Zoomed in past 100%, the pictures of what is not vector are made finer, up to
  what a printer is sent.
- `ZoomBox.Zoom`: both axes' zoom as one, set as `ZoomTo` does, for a percent field or a slider that keeps the
  content's proportions.
- `ZoomBox.FitsContent`: the content shown whole, as large as the view lets it be, and kept so as the view or the
  content changes size; zooming any other way turns it off. `ZoomBox.ZoomInCommand` and `ZoomOutCommand` step the zoom
  by `ZoomStep` and are off at its limits.
- `PrintPreview` asks for the paper's own size, so it can be zoomed in a `ZoomBox`; `PrintPreview.Zoom` makes its
  pictures finer zoomed in.
- `FactorToPercentConverter` and `FactorToLogarithmConverter`, to bind a percent field and a slider two-way to a zoom.

### Fixed

- A window's adorners laid out while its frame was recorded no longer apply the bindings waiting for the next frame:
  what those moved was marked after the window recorded and lost, so an element moved by a binding in a window's first
  frames - a slider's thumb - could be drawn at its old place until it moved again. `LayoutManager` has
  `ExecuteLayoutPassWhileRecording` for such a pass.
