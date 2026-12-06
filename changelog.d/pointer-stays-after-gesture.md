### Fixed

- Automation: the pointer stays where a gesture made inside the application left it - a hover, a click, a drag - as a
  hand's pointer does. Before, it went back to the system cursor once the gesture's call returned. Code that reads where
  the pointer is between gestures then found the system cursor, which a hidden desktop keeps in its corner: a universe's
  view, reading the pointer each frame, placed a click's object off the view. The system cursor answers again once a
  contact goes through the system's own input (`--os`), and once the client driving a running application disconnects.
