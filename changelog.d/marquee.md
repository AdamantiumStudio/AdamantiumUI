### Added

- `Marquee`, running text, as players show a song too long for its place. Its `Content` - a string, or anything its
  `ContentTemplate` shows (a song with its station's mark, a row of tags) - is laid out as long as it is along
  `Orientation`, and where it is longer than the marquee, moved along it at `Speed`, to the left or up, as `Behavior`
  says: `Loop`, round and round as a ribbon, its beginning again right after its end with `Gap` between them; or
  `Return`, to its end and back. It is held for `Pause` each time its beginning is in place. Content that fits stands
  still; other content, or content of another length - the next song - begins at its beginning; another speed, gap or
  pause goes on from where it is. Content that is an element stands in one place only, so it runs to its end and back.
  Automation reads it once, whichever of the content and its copy is in sight. It takes frames only while shown, too
  long and moving. The sandbox has a Running text page.
