### Added

- `TreeView.Filter` says which nodes a tree shows, at every level, as `CollectionView.Filter` does for a list: the roots
  and each open branch's children are shown through a view that filters them, followed as they change - on another
  thread too - and let go of as the branch closes. A node with no child passed has no expander. A search passes the
  parents of what it finds too. Filtered, every branch with a child to show is open, so what the filter passes is in
  sight; the filter taken off, the branches open before it are open again. The selection is kept through it all, a
  chosen node the filter hides among it.

### Fixed

- An open tree branch whose last child was taken away kept its expander, open over nothing; it now loses it, and gets
  it back when a child comes.
