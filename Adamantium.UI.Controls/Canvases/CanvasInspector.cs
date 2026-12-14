using System.Collections;
using Adamantium.MVVM;
using Adamantium.UI.Core;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>The inspector of an <see cref="InfiniteCanvas"/>: the tool's settings with nothing selected, the selection's
/// properties otherwise, and a list of everything on the plane. It picks sections for the canvas's own item kinds.</summary>
public class CanvasInspector : Control, ICanvasPart
{
    public static readonly AdamantiumProperty CanvasProperty = AdamantiumProperty.Register(nameof(Canvas),
        typeof(InfiniteCanvas), typeof(CanvasInspector), new PropertyMetadata(null, OnCanvasChanged));

    /// <summary>Whether the face showing is what is on the plane - one of the faces with <see cref="ShowsProperties"/>
    /// and <see cref="ShowsNodes"/>. Two-way, because the tabs and toggles that drive them are one choice.</summary>
    public static readonly AdamantiumProperty ShowsStructureProperty = AdamantiumProperty.Register(
        nameof(ShowsStructure), typeof(Boolean), typeof(CanvasInspector),
        new PropertyMetadata(false, PropertyMetadataOptions.BindsTwoWayByDefault, OnFaceChanged));

    public static readonly AdamantiumProperty ShowsPropertiesProperty = AdamantiumProperty.Register(
        nameof(ShowsProperties), typeof(Boolean), typeof(CanvasInspector),
        new PropertyMetadata(true, PropertyMetadataOptions.BindsTwoWayByDefault, OnFaceChanged));

    /// <summary>What the panel calls itself - what it is about right now, which is what makes a change of contents read
    /// as one panel following you rather than two taking turns.</summary>
    public static readonly AdamantiumProperty HeaderProperty = AdamantiumProperty.Register(nameof(Header),
        typeof(String), typeof(CanvasInspector), new PropertyMetadata(null));

    /// <summary>What is selected, as the property grid takes it.</summary>
    public static readonly AdamantiumProperty SelectionProperty = AdamantiumProperty.Register(nameof(Selection),
        typeof(IEnumerable), typeof(CanvasInspector), new PropertyMetadata(null));

    /// <summary>Everything on the plane, TOPMOST first - the same order the drawing is stacked in, so "bring to front"
    /// needs no explaining.</summary>
    public static readonly AdamantiumProperty StructureProperty = AdamantiumProperty.Register(nameof(Structure),
        typeof(IEnumerable), typeof(CanvasInspector), new PropertyMetadata(null));

    /// <summary>How many of what is on the plane the list shows - all of it, or what the plane's search found.</summary>
    public static readonly AdamantiumProperty FoundCountProperty = AdamantiumProperty.Register(nameof(FoundCount),
        typeof(int), typeof(CanvasInspector), new PropertyMetadata(0));

    /// <summary>Whether a drawing's own actions are offered - writing it out as SVG, reading one in, clearing it. On by
    /// default; off where the plane is not the drawing itself, as marks on the sheets of a document.</summary>
    public static readonly AdamantiumProperty ShowsDrawingActionsProperty = AdamantiumProperty.Register(
        nameof(ShowsDrawingActions), typeof(bool), typeof(CanvasInspector),
        new PropertyMetadata(true, static (component, _) => ((CanvasInspector)component).ReadKind()));

    public int FoundCount
    {
        get => GetValue<int>(FoundCountProperty);
        private set => SetCurrentValue(FoundCountProperty, value);
    }

    public bool ShowsDrawingActions
    {
        get => GetValue<bool>(ShowsDrawingActionsProperty);
        set => SetValue(ShowsDrawingActionsProperty, value);
    }

    /// <summary>How much is on the plane - the theme says it over the list, where what is on the plane is being looked
    /// at anyway. Counted here rather than left to the application: a panel that lists everything and cannot say how
    /// much of it there is makes the count something to go and find elsewhere.</summary>
    public static readonly AdamantiumProperty ItemCountProperty = AdamantiumProperty.Register(nameof(ItemCount),
        typeof(int), typeof(CanvasInspector), new PropertyMetadata(0));

    public int ItemCount
    {
        get => GetValue<int>(ItemCountProperty);
        private set => SetCurrentValue(ItemCountProperty, value);
    }

    /// <summary>The row picked in that list. Picking one selects it on the plane, because there is one selection and
    /// not two.</summary>
    public static readonly AdamantiumProperty ListedProperty = AdamantiumProperty.Register(nameof(Listed),
        typeof(ICanvasItem), typeof(CanvasInspector),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnListedChanged));

    private static readonly PropertyMetadata Hidden = new(Visibility.Collapsed);
    private static readonly PropertyMetadata Off = new(false);

    private static AdamantiumProperty Face(string name) =>
        AdamantiumProperty.Register(name, typeof(Visibility), typeof(CanvasInspector), Hidden);

    private static AdamantiumProperty Fact(string name) =>
        AdamantiumProperty.Register(name, typeof(Boolean), typeof(CanvasInspector), Off);

    /// <summary>Shown when nothing is selected: the tool in hand and what it will do next.</summary>
    public static readonly AdamantiumProperty ToolFaceProperty = Face(nameof(ToolFace));

    /// <summary>Shown when something selected has anything to set.</summary>
    public static readonly AdamantiumProperty SelectionFaceProperty = Face(nameof(SelectionFace));

    public static readonly AdamantiumProperty StructureFaceProperty = Face(nameof(StructureFace));

    /// <summary>Shown on a graph's second tab when its node kinds are the face chosen there.</summary>
    public static readonly AdamantiumProperty NodesFaceProperty = Face(nameof(NodesFace));

    /// <summary>Shown on the Inspector tab when the application has given content of its own for it
    /// (<see cref="InfiniteCanvas.InspectorContent"/>).</summary>
    public static readonly AdamantiumProperty OwnContentFaceProperty = Face(nameof(OwnContentFace));

    /// <summary>The node kinds as a face of the second tab, beside the layers - the third of the radio switches.</summary>
    public static readonly AdamantiumProperty ShowsNodesProperty = AdamantiumProperty.Register(nameof(ShowsNodes),
        typeof(Boolean), typeof(CanvasInspector),
        new PropertyMetadata(false, PropertyMetadataOptions.BindsTwoWayByDefault, OnFaceChanged));

    /// <summary>The tab showing: 0 the Inspector, 1 the second - what a tab control's index binds to.</summary>
    public static readonly AdamantiumProperty SelectedTabProperty = AdamantiumProperty.Register(nameof(SelectedTab),
        typeof(Int32), typeof(CanvasInspector),
        new PropertyMetadata(0, PropertyMetadataOptions.BindsTwoWayByDefault, OnFaceChanged));

    /// <summary>Whether the second tab adds nodes as well as listing the layers (<see cref="InfiniteCanvas.OffersNodes"/>).
    /// </summary>
    public static readonly AdamantiumProperty OffersNodesProperty = AdamantiumProperty.Register(nameof(OffersNodes),
        typeof(Boolean), typeof(CanvasInspector), new PropertyMetadata(false));

    /// <summary>The application's content for the Inspector tab (<see cref="InfiniteCanvas.InspectorContent"/>).</summary>
    public static readonly AdamantiumProperty OwnContentProperty = AdamantiumProperty.Register(nameof(OwnContent),
        typeof(Object), typeof(CanvasInspector), new PropertyMetadata(null));

    /// <summary>The application's word for the Inspector tab (<see cref="InfiniteCanvas.InspectorHeader"/>).</summary>
    public static readonly AdamantiumProperty OwnHeaderProperty = AdamantiumProperty.Register(nameof(OwnHeader),
        typeof(String), typeof(CanvasInspector), new PropertyMetadata(null));

    /// <summary>Marks a section as the selection frame's: shown only while several things are selected, and reading
    /// <see cref="InfiniteCanvas.SelectionFrame"/> - one object however many are selected.</summary>
    public static readonly AdamantiumProperty ReadsSelectionFrameProperty =
        AdamantiumProperty.RegisterAttached("ReadsSelectionFrame", typeof(Boolean), typeof(UIComponent),
            new PropertyMetadata(false));

    public static Boolean GetReadsSelectionFrame(IUIComponent element) =>
        element.GetValue<Boolean>(ReadsSelectionFrameProperty);

    public static void SetReadsSelectionFrame(IUIComponent element, Boolean value) =>
        element.SetValue(ReadsSelectionFrameProperty, value);

    // WHICH SECTIONS FIT WHAT IS SELECTED is no longer a row of flags here. There used to be one per kind of thing -
    // and one per VARIANT of a kind: has corners, has sides, has heads - so a panel had to be told about every kind the
    // canvas could hold, and the next kind meant a new flag here and an edit to three themes. The sets of lines now say
    // what they are for (see CanvasSectionSet), and what a thing IS answers them: ICanvasItem.Sort.

    /// <summary>Whether the actions that only mean something to a GRAPH are offered - lining nodes up, spreading them
    /// out, framing them, bringing them into view and the file the graph is kept in. Emptying the plane is NOT among
    /// them and is offered in both modes: it is about the canvas rather than about what is on it.</summary>
    public static readonly AdamantiumProperty GraphActionsProperty = Face(nameof(GraphActions));

    /// <summary>...and the ones that only mean something to a DRAWING: the file it is written out to and read back
    /// from. A drawing is written as SVG because other people's tools have a claim on it; a graph means something only
    /// here and is kept as JSON, which is why these two are not one pair of buttons.</summary>
    public static readonly AdamantiumProperty DrawingActionsProperty = Face(nameof(DrawingActions));

    /// <summary>Shown when clearing the whole plane is offered - everywhere, unless the plane's own actions are left out
    /// (<see cref="ShowsDrawingActions"/>).</summary>
    public static readonly AdamantiumProperty ClearActionProperty = Face(nameof(ClearAction));

    /// <summary>Whether the canvas is a <see cref="DrawingBoard"/> - which the rows that only mean something to a drawing
    /// are shown by.</summary>
    public static readonly AdamantiumProperty IsDrawingProperty = AdamantiumProperty.Register(nameof(IsDrawing),
        typeof(Boolean), typeof(CanvasInspector), new PropertyMetadata(false));

    /// <summary>Whether the canvas is a <see cref="NodeGraph"/>.</summary>
    public static readonly AdamantiumProperty IsGraphProperty = AdamantiumProperty.Register(nameof(IsGraph),
        typeof(Boolean), typeof(CanvasInspector), new PropertyMetadata(false));

    /// <summary>The plane this inspects.</summary>
    public InfiniteCanvas Canvas
    {
        get => GetValue<InfiniteCanvas>(CanvasProperty);
        set => SetValue(CanvasProperty, value);
    }

    public Boolean ShowsStructure
    {
        get => GetValue<Boolean>(ShowsStructureProperty);
        set => SetValue(ShowsStructureProperty, value);
    }

    public Boolean ShowsProperties
    {
        get => GetValue<Boolean>(ShowsPropertiesProperty);
        set => SetValue(ShowsPropertiesProperty, value);
    }

    public String Header
    {
        get => GetValue<String>(HeaderProperty);
        private set => SetCurrentValue(HeaderProperty, value);
    }

    public IEnumerable Selection
    {
        get => GetValue<IEnumerable>(SelectionProperty);
        private set => SetCurrentValue(SelectionProperty, value);
    }

    public IEnumerable Structure
    {
        get => GetValue<IEnumerable>(StructureProperty);
        private set => SetCurrentValue(StructureProperty, value);
    }

    public ICanvasItem Listed
    {
        get => GetValue<ICanvasItem>(ListedProperty);
        set => SetValue(ListedProperty, value);
    }

    public Boolean IsDrawing
    {
        get => GetValue<Boolean>(IsDrawingProperty);
        private set => SetCurrentValue(IsDrawingProperty, value);
    }

    public Boolean IsGraph
    {
        get => GetValue<Boolean>(IsGraphProperty);
        private set => SetCurrentValue(IsGraphProperty, value);
    }

    public Visibility ToolFace => GetValue<Visibility>(ToolFaceProperty);
    public Visibility SelectionFace => GetValue<Visibility>(SelectionFaceProperty);
    public Visibility StructureFace => GetValue<Visibility>(StructureFaceProperty);
    public Visibility NodesFace => GetValue<Visibility>(NodesFaceProperty);
    public Visibility OwnContentFace => GetValue<Visibility>(OwnContentFaceProperty);

    public Boolean ShowsNodes
    {
        get => GetValue<Boolean>(ShowsNodesProperty);
        set => SetValue(ShowsNodesProperty, value);
    }

    public Int32 SelectedTab
    {
        get => GetValue<Int32>(SelectedTabProperty);
        set => SetValue(SelectedTabProperty, value);
    }

    public Boolean OffersNodes
    {
        get => GetValue<Boolean>(OffersNodesProperty);
        private set => SetCurrentValue(OffersNodesProperty, value);
    }

    public Object OwnContent
    {
        get => GetValue(OwnContentProperty);
        private set => SetCurrentValue(OwnContentProperty, value);
    }

    public String OwnHeader
    {
        get => GetValue<String>(OwnHeaderProperty);
        private set => SetCurrentValue(OwnHeaderProperty, value);
    }

    public Visibility GraphActions => GetValue<Visibility>(GraphActionsProperty);
    public Visibility DrawingActions => GetValue<Visibility>(DrawingActionsProperty);

    public Visibility ClearAction => GetValue<Visibility>(ClearActionProperty);

    // EVERY ROW THE TEMPLATE READS IS A REGISTERED PROPERTY, including the fixed lists and the two commands.
    // {TemplateBinding} resolves an AdamantiumProperty on the templated parent and nothing else: pointed at a plain
    // CLR property it finds none, and applying the template THROWS - which a theme swallows, so the control simply
    // comes up with no template at all. Measured exactly that: an inspector 340 wide and 0 tall, in all three themes.
    private static readonly IReadOnlyList<CanvasGridStyle> Grids =
        [CanvasGridStyle.Dots, CanvasGridStyle.Lines, CanvasGridStyle.None, CanvasGridStyle.Transparent];

    private static readonly IReadOnlyList<CanvasArrowHead> Heads =
        [CanvasArrowHead.None, CanvasArrowHead.Barbs, CanvasArrowHead.Triangle];

    private static readonly IReadOnlyList<CanvasCurve> Kinds =
        [CanvasCurve.Bezier, CanvasCurve.BSpline, CanvasCurve.Nurbs];

    // A TEXTURE's own catalogs. Every one of them is a brush's property and not the canvas's: what is offered here is
    // the whole of what the engine can paint a picture with, so a plane is not a poorer place to use a texture than a
    // control in a window is.
    private static readonly IReadOnlyList<Stretch> Filling =
        [Stretch.Fill, Stretch.Uniform, Stretch.UniformToFill, Stretch.None];

    private static readonly IReadOnlyList<TileMode> Tiling =
        [TileMode.None, TileMode.Tile, TileMode.FlipX, TileMode.FlipY, TileMode.FlipXY];

    private static readonly IReadOnlyList<ImageBackgroundState> Grounding =
        [ImageBackgroundState.WhenEmpty, ImageBackgroundState.Always, ImageBackgroundState.Never];

    // WHAT CAN BE CHOSEN is NOT kept here any more - the grids a plane can wear, the ends an arrow takes, the ways a
    // picture fills its tile. They are the canvas's own (see InfiniteCanvas.GridStyles and the rest), and a line that
    // offers one reaches it through this panel's Canvas. Kept here as well, they were a second list to hold in step
    // with the first for no gain at all.

    /// <summary>The catalogs, straight off the canvas - so the row that names a node's kind offers exactly what the
    /// palette offers and the two cannot drift apart.</summary>
    public static readonly AdamantiumProperty NodeKindsProperty = AdamantiumProperty.Register(nameof(NodeKinds),
        typeof(IEnumerable), typeof(CanvasInspector), new PropertyMetadata(null));

    public static readonly AdamantiumProperty SocketKindsProperty = AdamantiumProperty.Register(nameof(SocketKinds),
        typeof(IEnumerable), typeof(CanvasInspector), new PropertyMetadata(null));

    /// <summary>Puts one more socket on the selected node, down the side the plus was pressed on.</summary>
    public static readonly AdamantiumProperty AddSocketCommandProperty = AdamantiumProperty.Register(
        nameof(AddSocketCommand), typeof(ICommand), typeof(CanvasInspector), new PropertyMetadata(null));

    /// <summary>...and takes THAT one away - the bin beside a socket's own name, because asked through a count
    /// "drop the second of three" takes the third.</summary>
    public static readonly AdamantiumProperty RemoveSocketCommandProperty = AdamantiumProperty.Register(
        nameof(RemoveSocketCommand), typeof(ICommand), typeof(CanvasInspector), new PropertyMetadata(null));

    /// <summary>Sizes what is selected to the PICTURE painted on it - its own pixels, so its proportions are the
    /// photographer's and not whatever rectangle the hand happened to drag out. The one thing about a texture a person
    /// cannot do by typing: nobody knows a file is 1024 by 768 until the picture is in front of them.</summary>
    public static readonly AdamantiumProperty ActualSizeCommandProperty = AdamantiumProperty.Register(
        nameof(ActualSizeCommand), typeof(ICommand), typeof(CanvasInspector), new PropertyMetadata(null));

    /// <summary>The graph's <see cref="NodeGraph.FrameCommand"/>; null on any other plane.</summary>
    public static readonly AdamantiumProperty FrameCommandProperty = AdamantiumProperty.Register(
        nameof(FrameCommand), typeof(ICommand), typeof(CanvasInspector), new PropertyMetadata(null));

    /// <summary>The board's <see cref="DrawingBoard.ExportSvgCommand"/>; null on any other plane.</summary>
    public static readonly AdamantiumProperty ExportSvgCommandProperty = AdamantiumProperty.Register(
        nameof(ExportSvgCommand), typeof(ICommand), typeof(CanvasInspector), new PropertyMetadata(null));

    /// <summary>The board's <see cref="DrawingBoard.ImportSvgCommand"/>; null on any other plane.</summary>
    public static readonly AdamantiumProperty ImportSvgCommandProperty = AdamantiumProperty.Register(
        nameof(ImportSvgCommand), typeof(ICommand), typeof(CanvasInspector), new PropertyMetadata(null));

    public ICommand FrameCommand => GetValue<ICommand>(FrameCommandProperty);

    public ICommand ExportSvgCommand => GetValue<ICommand>(ExportSvgCommandProperty);

    public ICommand ImportSvgCommand => GetValue<ICommand>(ImportSvgCommandProperty);

    public IEnumerable NodeKinds => GetValue<IEnumerable>(NodeKindsProperty);

    public IEnumerable SocketKinds => GetValue<IEnumerable>(SocketKindsProperty);

    public ICommand AddSocketCommand => GetValue<ICommand>(AddSocketCommandProperty);

    public ICommand RemoveSocketCommand => GetValue<ICommand>(RemoveSocketCommandProperty);

    public ICommand ActualSizeCommand => GetValue<ICommand>(ActualSizeCommandProperty);

    public CanvasInspector()
    {
        // At DEFAULT priority, which is the whole point: written the ordinary way these would sit in the Local slot,
        // and Local outranks Binding for good - an application that wanted to answer the plus itself could never get
        // a {Binding} through.
        SetValue(AddSocketCommandProperty, new AdamantiumCommand<object>(side => Socketed(side, true), _ => Changes()),
            ValuePriority.Default);
        SetValue(RemoveSocketCommandProperty, new AdamantiumCommand<object>(socket => Socketed(socket, false), _ => Changes()),
            ValuePriority.Default);
        SetValue(ActualSizeCommandProperty, new AdamantiumCommand(() => Actual(), Changes), ValuePriority.Default);
    }

    // A plane only looked at is changed from here no more than from the plane itself.
    private bool Changes() => Canvas is not { IsReadOnly: true };

    private void OnReadOnlyChanged(object sender, EventArgs e)
    {
        (GetValue<ICommand>(AddSocketCommandProperty) as AdamantiumCommand<object>)?.RaiseCanExecuteChanged();
        (GetValue<ICommand>(RemoveSocketCommandProperty) as AdamantiumCommand<object>)?.RaiseCanExecuteChanged();
        (GetValue<ICommand>(ActualSizeCommandProperty) as AdamantiumCommand)?.RaiseCanExecuteChanged();
    }

    // EVERY selected picture at once, and each at its OWN size: "the picture's own size" is a different number for
    // each of them, which is the one thing a selection cannot be given as one value.
    private void Actual()
    {
        if (Canvas is not { IsReadOnly: false } canvas || canvas.Selection.Count == 0) return;

        canvas.BeginEdit("Actual size");
        try
        {
            foreach (var item in canvas.Selection)
            {
                if (item is not ElementItem { Tiled.Source: { } picture } element) continue;
                if (picture.Width <= 0 || picture.Height <= 0) continue;

                element.Width = picture.Width;
                element.Height = picture.Height;
            }

            canvas.Scene?.Touch();
        }
        finally
        {
            canvas.EndEdit();
        }
    }

    // ONE node, not all of them: the panel shows the sockets of what is selected, and adding "one more input" to
    // twenty nodes at once is not what the plus beside one list of them says.
    private void Socketed(object which, bool adding)
    {
        if (Canvas is not { IsReadOnly: false } canvas) return;

        foreach (var item in canvas.Selection)
        {
            if (item is not ElementItem { Model: ICanvasNode node }) continue;

            if (adding)
            {
                var out_ = String.Equals(which as string, "Out", StringComparison.OrdinalIgnoreCase);
                var sockets = out_ ? node.Outputs : node.Inputs;
                var made = node.NewSocket(canvas.Say(out_ ? "OutputName" : "InputName", new Adamantium.Localization.PhraseArgument("number", sockets.Count + 1)));

                if (made != null) sockets.Add(made);
            }
            else if (which is ICanvasSocket socket)
            {
                if (!node.Inputs.Remove(socket)) node.Outputs.Remove(socket);
            }

            canvas.Scene?.Touch();
            return;
        }
    }

    private PropertyGrid _grid;
    private PropertyGrid _tools;
    private TextBox _find;

    /// <summary>Hands the canvas the grid that shows what is selected, so that a number typed into a row becomes a step
    /// in the canvas's memory and a repaint of the plane. The canvas does the listening because it is the specialized
    /// one: a property grid is a general-purpose control and must not learn what a scene or a history is.</summary>
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        if (_grid != null) _grid.ValueChanged -= OnRowWritten;
        UnhookFind();

        _grid = GetTemplateChild("PART_Selected") as PropertyGrid;
        _tools = GetTemplateChild("PART_Tool") as PropertyGrid;
        _find = GetTemplateChild("PART_Find") as TextBox;
        ReadFind();
        if (_find != null)
        {
            _find.PropertyChanged += OnFindTyped;
            _find.KeyDown += OnFindKey;
        }

        // An EDIT can change which sections apply - a picture painted onto a surface brings a texture's lines with it -
        // and nothing else would ever say so: the selection has not changed, and the scene's own signal is about what
        // is on the plane rather than about what a panel should be showing.
        if (_grid != null) _grid.ValueChanged += OnRowWritten;

        Wire();

        // A NEW TEMPLATE MEANS A NEW THEME, and a theme can ship a different default set - so what was kept from the
        // last one is dropped rather than carried into a panel it was not written for.
        _selectionSections?.Discard(shownToo: true);
        _toolSections?.Discard(shownToo: true);
        _selectionSections = null;
        _toolSections = null;
        ForgetLayers();

        // THE SECTIONS, now that there is somewhere to put them. What the panel shows is worked out whenever the
        // selection or the tool changes - and both of those can have happened before this control had a template at
        // all, in which case the answer was handed to nobody.
        ReadSections();
        ReadTool();
    }

    public override void OnRemoveTemplate()
    {
        base.OnRemoveTemplate();

        if (_grid != null) _grid.ValueChanged -= OnRowWritten;
        UnhookFind();

        _grid = null;
        _tools = null;
        _find = null;
    }

    private void UnhookFind()
    {
        if (_find == null) return;

        _find.PropertyChanged -= OnFindTyped;
        _find.KeyDown -= OnFindKey;
    }

    private void OnFindTyped(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property == TextBox.TextProperty && Canvas is { } canvas) canvas.SearchText = _find?.Text ?? string.Empty;
    }

    /// <summary>Also discards the sections the theme made for it that it was not showing: they are its own, and the
    /// discard of its tree does not reach what is out of the tree.</summary>
    protected override void OnDiscarded()
    {
        base.OnDiscarded();
        _selectionSections?.Discard(shownToo: false);
        _toolSections?.Discard(shownToo: false);
        LetGoOfFound();
    }

    private InfiniteCanvas _found;

    // Standing in a canvas and told of none, it is that canvas's: wherever in the panel's template it is, and whenever it
    // is first shown. Kept while it is out of the tree with its canvas - a tab turned away from.
    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        if (Canvas == null || ReferenceEquals(Canvas, _found))
        {
            InfiniteCanvas around = null;
            for (var at = VisualParent; at != null && around == null; at = at.VisualParent)
            {
                around = at as InfiniteCanvas;
            }

            if (around != null && !ReferenceEquals(around, Canvas))
            {
                _found = around;
                SetCurrentValue(CanvasProperty, around);
            }
        }

        return base.MeasureOverride(availableSize);
    }

    private void LetGoOfFound()
    {
        if (_found != null && ReferenceEquals(Canvas, _found))
        {
            SetCurrentValue(CanvasProperty, null);
        }

        _found = null;
    }

    // A set handed in anew - a control's or the application's - is shown at once, not at the next pick.
    private void OnSectionsChanged(object sender, EventArgs e)
    {
        ForgetLayers();
        ReadAll();
    }

    private void OnRowWritten(object sender, PropertyValuesChangedEventArgs e)
    {
        ReadSections();
        ReadHeader();
    }

    private void Wire()
    {
        if (Canvas != null) Canvas.Inspector = _grid;
    }

    private static void OnCanvasChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not CanvasInspector inspector) return;

        if (e.OldValue is InfiniteCanvas old && ReferenceEquals(old.Inspector, inspector._grid)) old.Inspector = null;

        if (e.OldValue is InfiniteCanvas was)
        {
            was.SelectionChanged -= inspector.OnSelectionChanged;
            was.ToolChanged -= inspector.OnToolChanged;
            was.PlaneChanged -= inspector.OnPlaneChanged;
            was.SearchTextChanged -= inspector.OnSearched;
            was.SearchAsked -= inspector.OnSearchAsked;
            was.SectionsChanged -= inspector.OnSectionsChanged;
            was.IsReadOnlyChanged -= inspector.OnReadOnlyChanged;
            was.InspectorChanged -= inspector.OnInspectorChanged;
        }

        if (e.OldValue is NodeGraph wasGraph)
        {
            wasGraph.NodeKindsChanged -= inspector.OnKindsChanged;
            wasGraph.SocketKindsChanged -= inspector.OnKindsChanged;
        }

        if (e.NewValue is InfiniteCanvas now)
        {
            now.SelectionChanged += inspector.OnSelectionChanged;
            now.ToolChanged += inspector.OnToolChanged;
            now.PlaneChanged += inspector.OnPlaneChanged;
            now.SearchTextChanged += inspector.OnSearched;
            now.SearchAsked += inspector.OnSearchAsked;
            now.SectionsChanged += inspector.OnSectionsChanged;
            now.IsReadOnlyChanged += inspector.OnReadOnlyChanged;
            now.InspectorChanged += inspector.OnInspectorChanged;
        }

        inspector.OnReadOnlyChanged(inspector, EventArgs.Empty);

        inspector.ForgetLayers();

        if (e.NewValue is NodeGraph nowGraph)
        {
            nowGraph.NodeKindsChanged += inspector.OnKindsChanged;
            nowGraph.SocketKindsChanged += inspector.OnKindsChanged;
        }

        inspector.Wire();
        if (e.NewValue is InfiniteCanvas shown) inspector.Turn(shown.InspectorFace);
        inspector.ReadAll();
    }

    // The canvas holds which face is shown - the folded panel's tabs turn it too - and this follows it.
    private void OnInspectorChanged(object sender, EventArgs e)
    {
        if (Canvas is not { } canvas) return;

        ReadKind();
        Turn(canvas.InspectorFace);
    }

    private void OnSelectionChanged(object sender, EventArgs e)
    {
        // WHAT WAS REACHED FOR LAST, remembered here and nowhere else. Picking something up is a person pointing at
        // the thing they mean; the panel shows it, even if a tool was picked up a moment earlier.
        _toolWanted = false;
        Read();
    }

    private void OnPlaneChanged(object sender, EventArgs e)
    {
        ListSoon();
        ReadHeader();
    }

    // The edits of the moment are listed once, before the next frame: a plane filled item by item is not listed again
    // for each item. The counts always are; the list's rows only while it is shown, and when it is turned to.
    private void ListSoon()
    {
        _listStale = true;
        if (_listPosted) return;

        _listPosted = true;
        PostToLoop(_listPostedAction ??= ListPosted);
    }

    // Listed meanwhile - another canvas, a search - it is not listed again.
    private void ListPosted()
    {
        _listPosted = false;
        if (_listStale && !IsDiscarded) ReadStructure(rows: ShowsStructure);
    }

    private bool _listStale;
    private bool _listPosted;
    private Action _listPostedAction;

    private void OnSearched(object sender, EventArgs e)
    {
        ReadFind();
        ReadStructure();
    }

    private void ReadFind()
    {
        var wanted = Canvas?.SearchText ?? string.Empty;
        if (_find != null && _find.Text != wanted) _find.Text = wanted;
    }

    private void OnSearchAsked(object sender, EventArgs e)
    {
        ShowsStructure = true;
        _find?.Focus();
        _find?.SelectAll();
    }

    private void OnFindKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || Canvas is not { } canvas || string.IsNullOrEmpty(canvas.SearchText)) return;

        canvas.SearchText = string.Empty;
        e.Handled = true;
    }

    private void OnToolChanged(object sender, EventArgs e)
    {
        // ...and picking up a TOOL is a person saying what they are about to do, so its settings come forward - with
        // whatever is selected left exactly as it is. A tool that selects what it touches is the exception: reaching
        // for it is reaching for what is on the plane.
        _toolWanted = Canvas?.Tool is not null and not SelectTool;

        ReadTool();
        ReadSections();
    }

    // Which of the two faces the person asked for last - see the note where the faces are settled.
    private bool _toolWanted;

    // FOLLOWED rather than taken once. A page states its catalogs with bindings, and a binding is pushed after the
    // canvas has been templated and its panes have handed it round - so a panel that read them when it was given the
    // canvas read null, and the lines that name a kind stood blank for ever beside a node that plainly has one.
    private void OnKindsChanged(object sender, EventArgs e) => ReadKinds();

    private void ReadKinds()
    {
        SetCurrentValue(NodeKindsProperty, (Canvas as NodeGraph)?.NodeKinds);
        SetCurrentValue(SocketKindsProperty, (Canvas as NodeGraph)?.SocketKinds);
    }

    private void ReadAll()
    {
        ReadKinds();
        ReadKind();

        Read();
        ReadTool();
        ReadFind();
        ReadStructure();
    }

    // ONE CHOICE said as switches, so radios and a tab control can drive it: the one just turned on wins. The canvas
    // holds the choice; without one it is held here.
    private static void OnFaceChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not CanvasInspector inspector || inspector._settling) return;

        var on = e.NewValue is true;
        var face = e.Property == ShowsPropertiesProperty ? (on ? CanvasInspectorFace.Properties : inspector.SecondFace)
            : e.Property == ShowsStructureProperty ? (on ? CanvasInspectorFace.Layers : CanvasInspectorFace.Properties)
            : e.Property == ShowsNodesProperty ? (on ? CanvasInspectorFace.Nodes : CanvasInspectorFace.Layers)
            : e.NewValue is 0 ? CanvasInspectorFace.Properties : inspector.SecondFace;

        // The canvas tells of a change back, and this turns then; the same face again changes nothing there, so the
        // switches are set back here.
        if (inspector.Canvas is { } canvas && canvas.InspectorFace != face)
        {
            canvas.SetCurrentValue(InfiniteCanvas.InspectorFaceProperty, face);
        }
        else
        {
            inspector.Turn(face);
        }
    }

    private CanvasInspectorFace SecondFace =>
        Canvas?.SecondFace ?? _secondFace ?? CanvasInspectorFace.Layers;

    // Every switch set to the face, and what it shows read.
    private void Turn(CanvasInspectorFace face)
    {
        if (face != CanvasInspectorFace.Properties) _secondFace = face;

        _settling = true;
        try
        {
            SetCurrentValue(ShowsPropertiesProperty, face == CanvasInspectorFace.Properties);
            SetCurrentValue(ShowsStructureProperty, face == CanvasInspectorFace.Layers);
            SetCurrentValue(ShowsNodesProperty, face == CanvasInspectorFace.Nodes);
            SetCurrentValue(SelectedTabProperty, face == CanvasInspectorFace.Properties ? 0 : 1);
        }
        finally
        {
            _settling = false;
        }

        Read();
        if (ShowsStructure && _listStale) ReadStructure();
    }

    private bool _settling;
    private CanvasInspectorFace? _secondFace;

    private void ReadKind()
    {
        IsDrawing = Canvas is DrawingBoard;
        IsGraph = Canvas is NodeGraph;
        OffersNodes = Canvas?.OffersNodes ?? false;
        OwnContent = Canvas?.InspectorContent;
        OwnHeader = Canvas?.InspectorHeader;
        SetCurrentValue(GraphActionsProperty, Shown(IsGraph));
        SetCurrentValue(DrawingActionsProperty, Shown(IsDrawing && ShowsDrawingActions));
        SetCurrentValue(ClearActionProperty, Shown(ShowsDrawingActions));

        var board = Canvas as DrawingBoard;
        SetCurrentValue(FrameCommandProperty, (Canvas as NodeGraph)?.FrameCommand);
        SetCurrentValue(ExportSvgCommandProperty, board?.ExportSvgCommand);
        SetCurrentValue(ImportSvgCommandProperty, board?.ImportSvgCommand);
    }

    // The settings sections for the tool in hand, matched by the tool's own name, so an added tool can have settings.
    private void ReadTool() =>
        Fill(_tools, ToolSets(), Names(Canvas?.Tool));

    // The list as the plane is now; without its rows, only counted - the rows wait for the list to be turned to.
    private void ReadStructure(bool rows = true)
    {
        if (Canvas is not { } canvas)
        {
            _listStale = false;
            Structure = null;
            ItemCount = 0;
            return;
        }

        if (!rows)
        {
            var count = 0;
            var found = 0;
            foreach (var item in canvas.ShownItems())
            {
                count++;
                if (canvas.Matches(item)) found++;
            }

            ItemCount = count;
            FoundCount = found;
            return;
        }

        _listStale = false;

        // TOPMOST FIRST, so the list reads the way the drawing is stacked. A fresh list every time: the scene's own is
        // edited in place and tells a binding nothing.
        var listed = new List<ICanvasItem>(canvas.ShownItems());
        listed.Reverse();
        ItemCount = listed.Count;
        listed.RemoveAll(item => !canvas.Matches(item));

        Structure = listed;
        FoundCount = listed.Count;
    }

    private static void OnListedChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not CanvasInspector { Canvas: { } canvas } inspector || inspector._settling) return;
        if (e.NewValue is not ICanvasItem item) return;

        canvas.SelectMany([item], false);
    }

    private void Read()
    {
        var chosen = Canvas?.Selection;

        // THE LINES BEFORE WHAT THEY SHOW. The lines standing are those of what was selected before, and handed the new
        // selection first they read it as that: a wire picked after a node was asked for the node's kind and title.
        // Handed it after, a node picked after a wire would be. So when the lines change, the old selection is let go
        // of first.
        if (_grid != null && !Same(_grid.SectionsSource, SelectionWanted(chosen)))
        {
            Selection = null;
        }

        ReadSections();

        // A FRESH LIST every time, exactly as the structure face makes one: the canvas's selection is edited in place,
        // so handing the same instance over again is the same value as far as a property says - and the rows go on
        // showing what was selected when they were last built. Which is a panel full of blank lines beside a node that
        // plainly has a kind and a title.
        Selection = chosen == null ? null : new List<ICanvasItem>(chosen);
        ReadHeader();
    }

    private void ReadHeader()
    {
        var chosen = Canvas?.Selection;
        var many = chosen?.Count ?? 0;
        // The application's own content names what it shows itself.
        Header = !ShowsProperties || OwnContent != null ? null
            : many > 1 ? $"{many} objects selected"
            : many == 1 ? Placed(chosen[0])
            : null;
    }

    private string Placed(ICanvasItem item)
    {
        var place = Canvas?.PlaceOf(item);
        if (string.IsNullOrEmpty(place)) return null;

        return string.IsNullOrEmpty(item.Title) ? place : $"{item.Title} · {place}";
    }

    // Which sections apply, re-asked after edits that change the answer; the selection is not republished, which would
    // rebuild rows under the typing hand.
    private void ReadSections()
    {
        var chosen = Canvas?.Selection;
        var many = chosen?.Count ?? 0;

        // WHETHER THERE IS ANYTHING TO SHOW is the answer this gives - a kind of thing the sets say nothing about has
        // an empty page, and an empty page is not worth turning to. Asked of the SETS and not of a list of classes: a
        // list of classes has to be edited for every new kind, and the one written from an SVG was not on it, so a
        // whole imported drawing could not be painted.
        var lines = Fill(_grid, SelectionWanted(chosen));

        Fill(_tools, ToolSets(), Names(Canvas?.Tool));

        // Show whichever was reached for last, the tool or the selection.
        var anything = many > 0;
        var tool = _toolWanted || !anything;

        // The application's own content stands in for the canvas's pages.
        var own = OwnContent != null;

        SetCurrentValue(ToolFaceProperty, Shown(ShowsProperties && !own && tool));
        SetCurrentValue(SelectionFaceProperty, Shown(ShowsProperties && !own && !tool && anything && lines > 0));
        SetCurrentValue(OwnContentFaceProperty, Shown(ShowsProperties && own));
        SetCurrentValue(StructureFaceProperty, Shown(ShowsStructure));
        SetCurrentValue(NodesFaceProperty, Shown(ShowsNodes && OffersNodes));
    }

    /// <summary>The key the default set of SELECTION lines ships under. A theme links the dictionary that holds it, and
    /// an application that wants to replace the lot declares this key of its own.</summary>
    public const string SelectionSetsKey = "CanvasSelectionSections";

    /// <summary>...and the same for the page shown while nothing is selected - what the TOOL in hand is set by.</summary>
    public const string ToolSetsKey = "CanvasToolSections";

    // The theme's default sections, then the control's built-in ones, then the application's, each laid over the one
    // before; the default kept once built: the resource is not shared, and a fresh set per repaint would reset what the
    // user opened.
    private CanvasInspectorSections Sections(string key, CanvasInspectorSections builtIn, CanvasInspectorSections mine,
        ref CanvasInspectorSections kept, ref CanvasInspectorSections layered)
    {
        kept ??= ResourceManager?.FindResource(this, key) as CanvasInspectorSections;

        // The control's layer kept too, until the canvas or its sets change: a row written refreshes the panel.
        layered ??= kept == null ? builtIn : kept.With(builtIn);
        if (layered == null)
        {
            return mine;
        }

        // THE LAYING-OVER IS DONE EVERY TIME, and only the default is kept. What an application hands in can be bound,
        // and a binding arrives after the panel has been built - so a merge done once would be a merge done before the
        // application had said anything. It costs a list of references; the SECTIONS in it are the same objects either
        // way, which is what matters: they are what a person has opened and folded.
        return mine == null ? layered : layered.With(mine);
    }

    private CanvasInspectorSections SelectionSets() =>
        Sections(SelectionSetsKey, Canvas?.BuiltInInspectorSections, Canvas?.InspectorSections, ref _selectionSections,
            ref _selectionLayered);

    private CanvasInspectorSections ToolSets() =>
        Sections(ToolSetsKey, Canvas?.BuiltInToolSections, Canvas?.ToolSections, ref _toolSections, ref _toolLayered);

    private void ForgetLayers()
    {
        _selectionLayered = null;
        _toolLayered = null;
    }

    // What was built from the resource, until a new template says a new theme is in - that one can ship a different
    // default, and what was kept was not written for it.
    private CanvasInspectorSections _selectionSections;
    private CanvasInspectorSections _toolSections;
    private CanvasInspectorSections _selectionLayered;
    private CanvasInspectorSections _toolLayered;

    // The names every selected item answers to (class and narrowest kind); an empty list still matches the common sections.
    private static IReadOnlyList<string> Names(IReadOnlyList<ICanvasItem> chosen)
    {
        if (chosen == null || chosen.Count == 0) return null;

        var first = chosen[0];

        if (first == null) return null;

        var family = first.GetType().Name;
        var sort = first.Sort;

        for (var i = 1; i < chosen.Count; i++)
        {
            if (chosen[i] == null) return null;

            if (chosen[i].GetType().Name != family) family = null;
            if (!string.Equals(chosen[i].Sort, sort, StringComparison.Ordinal)) sort = null;
        }

        var names = new List<string>(2);

        if (family != null) names.Add(family);
        if (sort != null && sort != family) names.Add(sort);

        return names;
    }

    // A TOOL answers to its own name and its class, for the same reasons.
    // NO TOOL IS STILL A PAGE. The sets whose For is empty are about the CANVAS - the grid, the snap, how far it may
    // zoom - and they belong under every tool and under none. Answered with nothing at all, the page came up blank
    // whenever the hand was empty, and the canvas's own settings were reachable only while a tool was held.
    private static IReadOnlyList<string> Names(ICanvasTool tool) =>
        tool == null ? Array.Empty<string>() : new[] { tool.GetType().Name, tool.Name };

    // Hands a grid the sections that fit. Through SectionsSource, which is the grid's own door for an inspector that is
    // assembled rather than written out - see PropertyGrid.SectionsSource.
    private static int Fill(PropertyGrid grid, CanvasInspectorSections sections, IReadOnlyList<string> names) =>
        Fill(grid, Wanted(sections, names));

    private static int Fill(PropertyGrid grid, IReadOnlyList<PropertySection> wanted)
    {
        if (grid == null) return 0;

        // ONLY WHEN IT IS ACTUALLY DIFFERENT. This is worked out again after every write - a picture painted onto a
        // surface brings a texture's lines with it - and handing over a fresh list of the SAME sections still counts as
        // a change, so the grid would rebuild its rows on every keystroke. A person dragging across a color surface
        // writes continuously, and the row their popup belongs to was being taken out from under it mid-gesture.
        if (!Same(grid.SectionsSource, wanted)) grid.SectionsSource = wanted;

        return wanted?.Count ?? 0;
    }

    private IReadOnlyList<PropertySection> SelectionWanted(IReadOnlyList<ICanvasItem> chosen)
    {
        var wanted = Wanted(SelectionSets(), Names(chosen));
        if (wanted == null)
        {
            return null;
        }

        var many = chosen.Count > 1 && Any(chosen, item => item.IsPlaced);
        var kept = new List<PropertySection>(wanted.Count);

        foreach (var section in wanted)
        {
            if (GetReadsSelectionFrame(section))
            {
                if (!many)
                {
                    continue;
                }

                section.Target = Canvas?.SelectionFrame;
            }

            kept.Add(section);
        }

        return kept;
    }

    private static IReadOnlyList<PropertySection> Wanted(CanvasInspectorSections sections, IReadOnlyList<string> names) =>
        names == null || sections == null ? null : sections.For(names);

    private static bool Same(IEnumerable one, IReadOnlyList<PropertySection> other)
    {
        if (one == null) return other == null;
        if (other == null) return false;

        var at = 0;

        foreach (var section in one)
        {
            if (at >= other.Count || !ReferenceEquals(section, other[at])) return false;

            at++;
        }

        return at == other.Count;
    }

    private static Visibility Shown<T>(IReadOnlyList<ICanvasItem> chosen) where T : ICanvasItem =>
        Shown(Any(chosen, item => item is T));

    private static Visibility Shown(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;

    private static bool Any(IReadOnlyList<ICanvasItem> chosen, Func<ICanvasItem, bool> is_)
    {
        if (chosen == null) return false;

        foreach (var item in chosen)
        {
            if (is_(item)) return true;
        }

        return false;
    }

    protected override AutomationPeer OnCreateAutomationPeer() =>
        TemplatedParent == null ? new PaneAutomationPeer(this) : null;
}
