### Changed

- A canvas node is picked and moved by its body too, not only its strip: a press on a label or between the controls
  of what a node holds picks it, and a control there that takes input - focusable, as a field, a button or a list is -
  is still operated (`CanvasNode.IsHandle`). The themes turn off text selection in a node, so its labels do not take the
  press.
