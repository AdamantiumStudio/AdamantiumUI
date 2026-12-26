### Added

- The print dialog's sheets preview zooms, with a status bar under the sheet as the document viewers have: the sheet's
  number between its arrows on the left, typed right in the bar, and on the right −, a small slider with 100% in its
  middle, + and the percent, whose card has 100%, "Whole sheet" and a percent field. The wheel and a pinch zoom too. 100% is the sheet as large as it prints. The sheet shows whole to begin with and stays whole as the
  dialog changes size, until it is zoomed. Zoomed in past 100%, the pictures of what is not vector are made finer, up to
  what a printer is sent.
- `ZoomBox.Zoom`: both axes' zoom as one, set as `ZoomTo` does, for a percent field that keeps the content's
  proportions; `ZoomBox.ZoomPosition`: the zoom as a place from 0 to 1 for a slider, 100% in its middle.
- `ZoomBox.FitsContent`: the content shown whole, as large as the view lets it be, and staying so as the view or the
  content changes size; zooming any other way turns it off. `ZoomBox.ZoomInCommand` and `ZoomOutCommand` step the zoom
  by `ZoomStep` and are off at its limits; `ResetZoomCommand` goes to 100%, `FitContentCommand` turns `FitsContent` on.
- `PrintDialog.IsZoomCardOpen` and `ToggleZoomCardCommand`: the preview's zoom card.
- Fluent's small slider (`Classes="Small"`), as macOS had it: a 12 handle, for a status bar.
- `PrintPreview` asks for the paper's own size, so it can be zoomed in a `ZoomBox`; `PrintPreview.Zoom` makes its
  pictures finer zoomed in.
- `FactorToPercentConverter`, to bind a percent field two-way to a zoom.

### Changed

- The controls' commands are MVVM's own `AdamantiumCommand`, and `AdamantiumCommand<T>` where a command is given
  something: `WebViewCommand`, `PrintDialogCommand`, `CanvasCommand` and `AudioPlayerCommand` are gone - each was the
  same class again. A canvas command that takes nothing is an `AdamantiumCommand`; `ZoomToCommand` takes an
  `ICanvasItem`, `NodeGraph.FrameCommand` a title, `AudioPlayer.RemoveTrackCommand` an `AudioTrack`, and
  `ZoomInCommand`, `ZoomOutCommand`, `AlignCommand`, `SpreadCommand` and the inspector's socket commands an `object`.

### Fixed

- A window's adorners laid out while its frame was recorded no longer apply the bindings waiting for the next frame:
  what those moved was marked after the window recorded and lost, so an element moved by a binding in a window's first
  frames - a slider's thumb - could be drawn at its old place until it moved again. `LayoutManager` has
  `ExecuteLayoutPassWhileRecording` for such a pass.
- A print page taken out of its window no longer counts one sheet meanwhile: the sheet it keeps stays among the count,
  so nothing bound to the two is put out of step meanwhile.
