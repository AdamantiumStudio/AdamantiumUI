### Added

- `PointPicker`: a picture to point at - a map, a chart, a texture. A press on it chooses `Point` there (a share of the
  picture's width and height, nought to one), a drag moves it and a double click runs `ActivateCommand` with it;
  the arrows move it too, farther with Shift. `PointerPoint` says where the pointer is over it. `Marks` (each an `IPointMark`) stand over the picture as
  `MarkTemplate` shows them and follow their collection and their `Position`. It is as high as its picture for the width
  it is given. Styled in Graphite, Fluent and MacOs; to automation its value is the point, `x, y`, and invoking it
  activates the point. On the Sandbox's Image page. Inside a `ZoomBox`, bind `PictureZoom` to its `Zoom`: the marks and
  the point's mark keep their size on the screen however far it zooms.
