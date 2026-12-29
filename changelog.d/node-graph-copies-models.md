### Added

- `ICanvasNode.Copy()`: the application's copy of its node. Copying, pasting and duplicating a `NodeGraph` node that
  stands for the application's node puts down that node's copy, and the copy joins the graph's `Nodes`, wired as the
  originals were between them. Undo takes it out again.
- The canvas's side panel has two tabs that are always there, folded too: **Inspector** and a second one - **Layers**
  on a board, **Add** on a `NodeGraph`, where two buttons switch between Layers and Nodes. The fold button stays at the
  end of the tab row, and on the folded strip each tab opens the panel on itself. `InfiniteCanvas.InspectorFace`,
  `ShowInspector(face)`, `InspectorContent` (an application's own content for the Inspector tab while something is
  selected; with nothing selected the tab shows the canvas's own settings), `NodeGraph.AskForNode()` (a node in the
  middle of the view).

### Changed

- **Breaking:** the `NodeGraph` node palette is the Nodes face of the panel's Add tab, not a floating pane. Dropping a
  wire over nothing or `AskForNode` turns the panel to it; picking a kind puts the node down and the list stays.
  `IsPaletteOpen`, `PaletteFace`, `PaletteAt` and `CanvasNodePalette.CloseCommand` are gone. A graph whose application
  turned its panel off (`ShowsInspector` off) offers no list; the Nodes face asked for where no list is offered
  (`ShowsNodePalette` off) is the Layers face.
- **Breaking:** folding the canvas's side panel always leaves its strip, with the button that opens it again and the
  tabs; `InfiniteCanvas.HidesFoldedInspector`, which took the folded panel away whole, is gone.

### Fixed

- Duplicating or pasting a node of a `NodeGraph` bound to `Nodes` put down a bare strip that the graph did not hold:
  it was not saved and did not run. A node whose `Copy()` gives nothing (the default) is now left out of the copy.
- A `NodeGraph` node inside a group, put back by an undo, stood on the plane twice: in its group and on its own.
- A `{TemplateBinding}` on a property the control had already set for itself - a `TabControl`'s `SelectedIndex`, chosen
  as its tabs arrived - never reached it: the control's own choice masked the template's value for good.
- `NodeGraph.Join` no longer joins a node that has left the plane: a kind picked from the list after the node whose
  wire asked for it was deleted is put down without a wire to nothing.
- An element a template built outside its visual tree - the content of a tab not selected yet - is a part of that
  template like the rest: it names the control as its templated parent, so a `GroupName` there is that control's own
  group, and it lets go of what draws it when the template is taken down. Markup records every element a template
  makes (`TemplateResult.AddPart`); what an `x:Shared="False"` factory in a template builds for each target is not
  one of its parts.
- A keyed `x:Shared="False"` resource is no longer built once for nothing beside the factory that builds it per ask.
- A tab picked by hand, or from the strip's overflow list, no longer masks a binding on the `TabControl`'s
  `SelectedIndex`: the strip went on following its source only until the first click.
