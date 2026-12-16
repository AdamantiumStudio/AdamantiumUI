### Fixed

- A plate put back when the world's code is given again - the editor building the game's code - stands at its place
  under its entity again, where it was moved. Before, it stood at a place the world removed in its next update: the
  place was gone from the scene's hierarchy, though the plate still showed.

### Added

- The scene's controls can be looked into as a visual tree explorer looks into a window (`IControlsInspection`, a
  satellite of a universe given its UI): while it picks, the pointer over a plate frames the control under it and a
  press chooses it, the control itself never pressed. The one chosen - by a press or by a tree of the controls - is
  framed in its plate; picking stopped takes the frames down and keeps the choice.
- `IUniverseUI.SourceThread`: where a binding on another thread - a window's inspector - writes the scene's controls.
- `ElementPropertiesBuilder` and `PropertyGrid.DefinitionBuilder`: an element inspected in a section per type that
  declares its registered properties, the most derived first, then a section of what its data context holds; an object
  value is one line, never opened. A builder may give one object several sections (`BuildSectionsFor`).
- `PropertyGrid.ShowValueOrigins`: a row of an element's registered property marks where its value comes from with a
  letter in a small square, in the strip left of its name - B binding, S style, T template, Tr trigger, L the element
  itself, A animation - its words in the tip; inherited, default and read-only values have none (`PropertyRow.Origin`,
  a `ValuePriority`). A value edited by hand is the element's own, not a binding's.
- `PropertyGrid.HideDefaultValues`: the rows of properties nothing gave a value are left out.
- Editors chosen by type when lines are built by reflection: a color swatch for a `Color` and a `Brush`, a field typed
  as markup writes it for a `Thickness` and a `CornerRadius` (`ThicknessDefinition`, `CornerRadiusDefinition`,
  `MarkupTextDefinition`), read by the type's own parser.
- An object a property holds - an aura, a shadow, a brush - is chosen by its kind from a drop-down of every concrete
  kind loaded (`ObjectDefinition`, `BrushDefinition`, `ObjectKind`) and opens into its own lines. A brush offers all its
  kinds; a solid one turned into a gradient keeps its color. `PropertyGrid.NoneText` and `RemoveText` name the choices.
- A brush edited in a `PropertyGrid` is replaced, never changed: the property gets a new brush with the edit in it, and
  the one it held - a theme's, or one other elements paint with - stays as it was. `SolidColorBrushDefinition` did so for a
  theme's or a frozen brush only, and recolored any other for everyone holding it; it needs a property with a setter now,
  and keeps the brush's opacity. `PropertyDefinition.Remembered` is gone with it.
- `Brush.Copy()` of a flowing noise or fractal flows on instead of standing still, and that of a `DrawingBrush` has a
  picture of its own.
- A color dragged in the `ColorPicker` over a fully transparent one is picked opaque: it stayed transparent, unseen.
- A list of objects - transitions, a gradient's stops - is a line of its own (`ListDefinition`): an item of any kind is
  added from its drop-down, a list made when there was none, and each item opens into its lines and can be removed
  (`ListItemDefinition`).
- `PropertyDefinition.EditsWhole`, `MeetValue`, `CanWriteInto` and `WritesThroughSetter`;
  `BindingExpressionBase.ChangeSource` runs a change inside the source's value where the source lives.

### Changed

- `AdornerLayer.SetHover`, `SetSelection` and the hover and selection adorners take any element (`IUIComponent`).
- The selection adorner has no corner handles: nothing drags them, and they hid the control's edges. The macOS themes'
  selection frame is 2 px, apart from the hover hairline.
- **Breaking:** the inspector's lines are named definitions, as what they are: `StringProperty` is `StringDefinition`,
  `NumericProperty` is `NumericDefinition`, and so with every other kind, in code and in markup. The namespace is the
  same. `SelectorProperty.Choices()` is `SelectorDefinition.GetChoices()`.
- `UIRoot3D.PointsPerMetre` is `PointsPerMeter` and `ScreenPlacement.PixelsPerMetre` is `PixelsPerMeter`: American
  spelling.

### Fixed

- An inspector row showing an element the object holds - a border's child, a content control's content - no longer takes
  it out of its tree: the row shows the element's type name, and the element stays where it was.
- Logic sat in the CLR wrappers of dependency properties, so a value written by a style, a binding, an animation or an
  inspector - anything but the setter - skipped it. It now runs on the property itself:
  - a living aura stood frozen: its clock follows `Turbulence` and `IsEnabled`;
  - `NoiseBrush.Animate` / `FlowSpeed` and `FractalBrush.Animate` / `MorphSpeed` did not start the flow;
  - a frozen brush took such a value and changed every place painting with it: a frozen brush now refuses any
    value (`AdamantiumComponent.Seal`), the setters' own checks removed;
  - `Path.FillRule` given in markup or a style never reached the geometry;
  - `CharacterStyle.BasedOn` / `ParagraphStyle.BasedOn` let a style be based on itself.
- Choosing another kind on an object line could throw "Collection was modified": the line's own lines rebuilt the grid
  under the row still writing. A write now runs as a pass of the grid; the build it asks for follows it.
- A value's origin letter stands in the row's left margin, clear of the name.
- A `Grid` measured with no limit asks for its star tracks by their weights: it asked only for their content, then shared
  that size by weight, and the content of one ran out of the grid - a body label's plate out of its root and its frame.
- A style's selector of classes alone (`.Link`, `.Link.Accent`) takes the elements that have them all: it took every
  element with no class, and left out one with a class more.
