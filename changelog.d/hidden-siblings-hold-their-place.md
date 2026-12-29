### Fixed

- An element that was hidden while another was raised by `ZIndex`, or was added beside it, could be drawn among its
  siblings' children once it was shown, not over or under them: a hidden element now holds its place in the paint order.
