### Fixed

- A binding now starts listening to its source before it reads the value. A change made on the source's own thread
  between the read and the subscription was lost, and the target went on showing the old value: a property grid row
  computed from several values could stay stale after they all changed at once.
