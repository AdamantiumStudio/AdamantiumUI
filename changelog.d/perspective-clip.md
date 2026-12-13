### Fixed

- **A clip inside an element turned in depth cuts where its edge shows.** `ClipToBounds` was cut by a box on the screen,
  worked out while the element stood face-on. Turned with perspective, such as a cube transition's face or a 3D tile,
  the clip's edge is a trapezoid, so what overflowed a scroll viewer showed on the side leaning away. A clip whose owner
  is turned in depth is now cut on the owner's own plane, pixel by pixel, in `ClipMath.fxh`. Its slot carries the
  owner's rectangle and the matrix from a device pixel to that plane, refreshed every frame as the element turns. The
  scissor keeps the box around the trapezoid, which cuts nothing it shows, for clips the nearest one's slot does not
  carry. A draw that takes its clip as uniforms, not from the table, still cuts by that box.
