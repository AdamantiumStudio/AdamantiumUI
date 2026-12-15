### Added

- `ICanvasNode.Problem` and `ICanvasSocket.IsAtFault`: an application says what is wrong with a node, in words for the
  person, and which of its sockets the problem lies at. The node is outlined in the theme's caution color with a "!"
  mark at its corner that says the problem on hover, and the socket is ringed in the same color. Both are null and
  false unless the application implements them; `CanvasNode.Problem` and `CanvasNodePin.IsAtFault` carry them on the
  plane.
- `Popup.FindPopupHost(element)` is public: the window an element stands in, or the one whose overlay holds it - where
  a card the element opens goes.
