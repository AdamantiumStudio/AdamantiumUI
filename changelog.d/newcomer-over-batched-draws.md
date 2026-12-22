### Fixed

- A control that starts drawing over an ellipse, a text, a polygon, a gradient, a pattern or a shape of any other kind
  drawn before it was put under it until the next whole walk of the frame: only the rectangles were asked what lies
  before it and after it. It is placed now by what it covers and what covers it, whatever draws that; where the recorded
  frame has no such place, the frame is walked.
- A control that starts drawing inside a cloned one was shown in one of the copies until the next whole walk.
- A control with a soft edge that starts drawing was drawn outside its layer, unfaded, until the next whole walk.
