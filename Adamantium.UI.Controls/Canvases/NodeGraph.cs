using System.Collections;
using Adamantium.MVVM;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>A graph of nodes on an <see cref="InfiniteCanvas"/>: the application's node objects, each shown as a
/// <see cref="CanvasNode"/>, the wires between their sockets, the list of kinds on its panel's second tab, and the titled
/// frames that comment on a group of them. Nothing is drawn by hand here - that is a <see cref="DrawingBoard"/>.</summary>
public class NodeGraph : InfiniteCanvas
{
    private readonly CanvasGraphHost _graph;
    private AdamantiumCommand<string> _comment;

    // Where the node last asked for goes, and the wire that asked; none is the middle of the view.
    private ElementItem _askedFrom;
    private CanvasNodePin _askedPin;
    private Vector2<double>? _askedWorld;

    // The plane kinds are dropped on.
    private IInputComponent _plane;

    // A graph is worked by hand - nodes come from the palette, wires from the sockets, the rest is selecting - so it
    // wears no tool rail unless an application asks for one.
    static NodeGraph()
    {
        ShowsToolRailProperty.OverrideMetadata(typeof(NodeGraph), new PropertyMetadata(false));
    }

    public NodeGraph()
    {
        _graph = new CanvasGraphHost(this);
        OffersNodes = ShowsNodePalette;
        // Turned away from the list, the ask is dropped: a node picked later is not joined to that old wire.
        InspectorChanged += (_, _) =>
        {
            if (InspectorFace != CanvasInspectorFace.Nodes) ForgetAsk();
        };
    }

    private void ForgetAsk()
    {
        _askedFrom = null;
        _askedPin = null;
        _askedWorld = null;
    }

    /// <summary>The GRAPH: the application's own node objects, one container made for each. Written from both sides -
    /// a node made on the plane appears here, one removed from here leaves the plane - so this collection is the only
    /// account of what the graph is, and the canvas keeps no second copy of it.
    /// <para>Nothing about it is a control: see <see cref="ICanvasNode"/> for the whole of what a node has to say.
    /// </para>
    /// <para>A change made here by the application is undoable when it is recorded as a step of
    /// <see cref="InfiniteCanvas.History"/> (<see cref="CanvasHistory.Record"/>). One made outside a step is not, and an
    /// undo to a step from before it takes the node off the plane and out of this collection.</para></summary>
    public static readonly AdamantiumProperty NodesProperty = AdamantiumProperty.Register(nameof(Nodes),
        typeof(IEnumerable), typeof(NodeGraph), new PropertyMetadata(null, OnNodesChanged));

    public IEnumerable Nodes
    {
        get => GetValue<IEnumerable>(NodesProperty);
        set => SetValue(NodesProperty, value);
    }

    private static void OnNodesChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is NodeGraph graph) graph._graph.SetNodes(e.NewValue as IEnumerable);
    }

    /// <summary>The application's node kinds (<see cref="ICanvasNodeKind"/>): the one list the palette, inspector and loader
    /// all read, and how the graph makes nodes.</summary>
    public static readonly AdamantiumProperty NodeKindsProperty = AdamantiumProperty.Register(nameof(NodeKinds),
        typeof(IEnumerable), typeof(NodeGraph), new PropertyMetadata(null, OnNodeKindsChanged));

    public IEnumerable NodeKinds
    {
        get => GetValue<IEnumerable>(NodeKindsProperty);
        set => SetValue(NodeKindsProperty, value);
    }

    /// <summary>The catalog of node kinds changed - what the palette rebuilds its sections on.</summary>
    public event EventHandler NodeKindsChanged;

    private static void OnNodeKindsChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not NodeGraph graph) return;

        graph._graph.SetKinds(e.NewValue as IEnumerable);
        graph.NodeKindsChanged?.Invoke(graph, EventArgs.Empty);
    }

    /// <summary>The kinds a SOCKET may carry, said the same way. Two sockets join when their kinds agree, so a name
    /// typed by hand is a wire that quietly will not go on.</summary>
    public static readonly AdamantiumProperty SocketKindsProperty = AdamantiumProperty.Register(nameof(SocketKinds),
        typeof(IEnumerable), typeof(NodeGraph), new PropertyMetadata(null, OnSocketKindsChanged));

    public IEnumerable SocketKinds
    {
        get => GetValue<IEnumerable>(SocketKindsProperty);
        set => SetValue(SocketKindsProperty, value);
    }

    /// <summary>The catalog of socket kinds changed - what the line that names what a socket carries offers.</summary>
    public event EventHandler SocketKindsChanged;

    private static void OnSocketKindsChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not NodeGraph graph) return;

        graph._graph.SetSocketKinds(e.NewValue as IEnumerable);
        graph.SocketKindsChanged?.Invoke(graph, EventArgs.Empty);
    }

    /// <summary>The application's FRAMES (<see cref="ICanvasFrame"/>), kept in step with what the plane draws both ways,
    /// as <see cref="Nodes"/> are: a frame drawn round the selection joins it, made by its sort in
    /// <see cref="FrameKinds"/>. Changes made here are undoable when recorded, as for <see cref="Nodes"/>. Set to null,
    /// the frames it held leave the plane, and frames drawn there stay the plane's own.</summary>
    public static readonly AdamantiumProperty FramesProperty = AdamantiumProperty.Register(nameof(Frames),
        typeof(IEnumerable), typeof(NodeGraph), new PropertyMetadata(null, OnFramesChanged));

    public IEnumerable Frames
    {
        get => GetValue<IEnumerable>(FramesProperty);
        set => SetValue(FramesProperty, value);
    }

    private static void OnFramesChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is NodeGraph graph) graph._graph.SetFrames(e.NewValue as IEnumerable);
    }

    /// <summary>The sorts of frame (<see cref="ICanvasFrameKind"/>): what makes a frame drawn on the plane, and the
    /// color of frames that have none of their own.</summary>
    public static readonly AdamantiumProperty FrameKindsProperty = AdamantiumProperty.Register(nameof(FrameKinds),
        typeof(IEnumerable), typeof(NodeGraph), new PropertyMetadata(null, OnFrameKindsChanged));

    public IEnumerable FrameKinds
    {
        get => GetValue<IEnumerable>(FrameKindsProperty);
        set => SetValue(FrameKindsProperty, value);
    }

    private static void OnFrameKindsChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is NodeGraph graph) graph._graph.SetFrameKinds(e.NewValue as IEnumerable);
    }

    /// <summary>The nodes standing wholly inside a frame, as the plane shows them now.</summary>
    public IReadOnlyList<ICanvasNode> NodesIn(ICanvasFrame frame) => _graph.NodesIn(frame);

    /// <summary>The frame item standing for an application's frame, or null while there is none.</summary>
    public CanvasFrameItem ItemOf(ICanvasFrame frame) => _graph.ItemOf(frame);

    /// <summary>Puts a node of that kind on the plane, at that point in the world - by adding it to
    /// <see cref="Nodes"/>, which is the only way anything gets onto the graph.
    /// <para>Returns what was added, or null when there is no collection to add to: a graph showing nodes it was never
    /// given cannot grow one.</para></summary>
    public ICanvasNode AddNode(String kind, Vector2<double> at) => _graph.Add(kind, at);

    /// <summary>Whether the list of node kinds is offered at all - as the Nodes face of the panel's second tab.</summary>
    public static readonly AdamantiumProperty ShowsNodePaletteProperty = AdamantiumProperty.Register(
        nameof(ShowsNodePalette), typeof(Boolean), typeof(NodeGraph),
        new PropertyMetadata(true, (component, e) => ((NodeGraph)component).OffersNodes = e.NewValue is true));

    public Boolean ShowsNodePalette
    {
        get => GetValue<Boolean>(ShowsNodePaletteProperty);
        set => SetValue(ShowsNodePaletteProperty, value);
    }

    /// <summary>Raised when a wire is let go over empty plane. See <see cref="CanvasWireDroppedEventArgs"/> for why the
    /// graph offers this instead of deciding it.</summary>
    public event EventHandler<CanvasWireDroppedEventArgs> WireDropped;

    /// <summary>Offers a dropped wire to whoever is listening. Called by the gesture; true when somebody took it.
    /// </summary>
    internal bool OfferWire(ElementItem item, CanvasNodePin pin, Vector2<double> world)
    {
        if (WireDropped != null)
        {
            var args = new CanvasWireDroppedEventArgs
            {
                FromItem = item,
                FromPin = pin,
                World = world,
                Screen = WorldToScreen(world)
            };

            WireDropped(this, args);
            if (args.Handled) return true;
        }

        // Nobody took it, so the graph offers what it can: the list of kinds it was given. Without one the wire is
        // simply abandoned, which is what letting go over nothing usually means.
        return OpenPalette(item, pin, world);
    }

    /// <summary>Raised when a node is asked for and the list of kinds turned to, so it can take the typing.</summary>
    internal event EventHandler NodeListAsked;

    /// <summary>Turns the panel to the list of kinds, for a node at that point in the world - for whoever wants one there
    /// and has no wire to join: a button, the tool that places one, or a double click on empty plane.</summary>
    public Boolean AskForNode(Vector2<double> world) => OpenPalette(null, null, world);

    /// <summary>Turns the panel to the list of kinds, for a node in the middle of the view.</summary>
    public Boolean AskForNode() => OpenPalette(null, null, null);

    private bool OpenPalette(ElementItem item, CanvasNodePin pin, Vector2<double>? world)
    {
        if (NodeKinds == null || Nodes == null || IsReadOnly || !ShowsNodePalette) return false;
        if (!ShowInspector(CanvasInspectorFace.Nodes)) return false;

        _askedFrom = item;
        _askedPin = pin;
        _askedWorld = world;
        NodeListAsked?.Invoke(this, EventArgs.Empty);

        return true;
    }

    /// <summary>Puts a node of that kind on the plane: at that point in the world, else where it was asked for, else in
    /// the middle of the view - and the wire that asked lands on it. Asked once: the next one goes in the middle of the
    /// view. Null while the graph is read-only, or the kind is not one it makes.</summary>
    public ICanvasNode Place(ICanvasNodeKind kind, Vector2<double>? at = null)
    {
        if (IsReadOnly || kind == null) return null;

        var from = _askedFrom;
        var pin = _askedPin;
        var seen = VisibleWorld;
        var where = at ?? _askedWorld ?? new Vector2<double>(seen.X + seen.Width / 2, seen.Y + seen.Height / 2);

        BeginEdit("Add node");
        try
        {
            var made = AddNode(kind.Kind, where);
            if (made == null) return null;

            // Answered: the ask is spent. Not before - a kind that made nothing leaves the wire still asking.
            ForgetAsk();

            // The wire arrives at the FIRST socket of the other side - the one an editor picks when a wire is dropped
            // on a node rather than on one of its sockets, because it is the only one it can pick without asking.
            if (pin != null && from != null && ItemOf(made) is { } item)
            {
                var node = item.Element as CanvasNode;
                var wanted = pin.IsInput ? node?.OutputPins : node?.InputPins;

                if (wanted is { Count: > 0 }) Join(from, pin, item, wanted[0]);
            }

            return made;
        }
        finally
        {
            EndEdit();
        }
    }

    // THE PLANE TAKES KINDS, whatever template it wears: the graph marks it a drop target itself, at the value's own
    // slot, and takes the mark back with the template.
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        _plane = ViewportElement;
        _plane.SetCurrentValue(DragDrop.AllowDropProperty, true);
        _plane.DragOver += OnKindDraggedOver;
        _plane.Drop += OnKindDropped;
    }

    public override void OnRemoveTemplate()
    {
        if (_plane != null)
        {
            _plane.DragOver -= OnKindDraggedOver;
            _plane.Drop -= OnKindDropped;
            _plane.ClearValue(DragDrop.AllowDropProperty, ValuePriority.Binding);
            _plane = null;
        }

        base.OnRemoveTemplate();
    }

    // Only a drag over the plane ITSELF is the graph's to answer: one bubbling up from a target inside a node is that
    // target's, and its position is not the plane's. A kind of this graph's own is taken in, as a copy - the list keeps
    // it. Anything else - and a kind over a pane standing on the plane, where its node would land hidden - is refused, so
    // its source does not give it up for a move nothing took; but left unhandled, for a command set on the plane to
    // answer.
    private void OnKindDraggedOver(object sender, DragDropEventArgs e)
    {
        if (e.Handled || !IsOffered(e)) return;

        if (IsReadOnly || OwnKind(e) == null || !IsOnPlane(e.OriginalSource))
        {
            e.Effects = DragDropEffects.None;
            return;
        }

        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    // ...and let go there: its node stands where it was let go.
    private void OnKindDropped(object sender, DragDropEventArgs e)
    {
        if (e.Handled || !IsOffered(e) || !IsOnPlane(e.OriginalSource) || OwnKind(e) is not { } kind) return;

        if (Place(kind, ScreenToWorld(e.Position)) != null) e.Handled = true;
    }

    // The drag is offered to the plane itself: what is under the pointer has no drop target of its own nearer.
    private bool IsOffered(DragDropEventArgs e) =>
        ReferenceEquals(DragDrop.TargetOf(e.OriginalSource as IUIComponent), _plane);

    private ICanvasNodeKind OwnKind(DragDropEventArgs e) =>
        e.Data?.Get<ICanvasNodeKind>() is { } kind && _graph.KindOf(kind.Kind) != null ? kind : null;

    /// <summary>The thing on the plane standing for that node, or null while it has not been made yet.</summary>
    public ElementItem ItemOf(ICanvasNode node) => _graph.ItemOf(node);

    /// <summary>WHAT DRAWS what a node carries, chosen for the type of the thing it is carrying. Given to the graph
    /// because the graph is what makes the containers: it hands each new node its template at birth.</summary>
    public static readonly AdamantiumProperty NodeContentSelectorProperty = AdamantiumProperty.Register(
        nameof(NodeContentSelector), typeof(DataTemplateSelector), typeof(NodeGraph),
        new PropertyMetadata(null, OnNodeContentSelectorChanged));

    public DataTemplateSelector NodeContentSelector
    {
        get => GetValue<DataTemplateSelector>(NodeContentSelectorProperty);
        set => SetValue(NodeContentSelectorProperty, value);
    }

    private static void OnNodeContentSelectorChanged(AdamantiumComponent component,
        AdamantiumPropertyChangedEventArgs e)
    {
        if (component is NodeGraph graph) graph._graph.SetContentSelector(e.NewValue as DataTemplateSelector);
    }

    /// <summary>Joins two nodes, the way the gesture does - for whoever answered <see cref="WireDropped"/> and has just
    /// made the node the wire was reaching for. Here and not in the application: the rules about what may be joined to
    /// what belong to the graph, not to whoever is adding to it. A node no longer on the plane is not joined.</summary>
    public ConnectionItem Join(ElementItem fromItem, CanvasNodePin from, ElementItem toItem, CanvasNodePin to)
    {
        if (Scene is not { } scene || !scene.Items.Contains(fromItem) || !scene.Items.Contains(toItem) ||
            !ConnectGesture.Joinable(scene, fromItem, from, toItem, to))
        {
            return null;
        }

        ConnectionItem.MakeRoom(scene, from.IsInput ? from : to);

        var wire = from.IsInput
            ? new ConnectionItem(toItem, to, fromItem, from)
            : new ConnectionItem(fromItem, from, toItem, to);

        scene.Add(wire);
        from.IsConnected = true;
        to.IsConnected = true;

        return wire;
    }

    /// <summary>How much room a new frame leaves round what it is drawn about, in WORLD units - and the strip at the
    /// top is that much again, so the title has somewhere to sit that is not over a node.</summary>
    public static readonly AdamantiumProperty FrameMarginProperty = AdamantiumProperty.Register(nameof(FrameMargin),
        typeof(Double), typeof(NodeGraph), new PropertyMetadata(20.0));

    public Double FrameMargin
    {
        get => GetValue<Double>(FrameMarginProperty);
        set => SetValue(FrameMarginProperty, value);
    }

    /// <summary>Draws a titled frame round what is selected - the parameter is the title, "Comment" when there is
    /// none.</summary>
    public AdamantiumCommand<string> FrameCommand => _comment ??= new AdamantiumCommand<string>(
        title => FrameSelection(title),
        _ => !IsReadOnly && Selection.Count > 0 && Scene != null);

    /// <summary>Draws a titled frame round what is selected and selects IT - the comment every graph editor has; with no
    /// title given, the theme's word for a comment. Null when nothing is selected. The frame holds nothing: what is
    /// inside it goes on being moved, wired and deleted without ever consulting it - see <see cref="CanvasFrameItem"/>.
    /// <para>With <see cref="Frames"/> set it becomes a frame of the application's, of the sort <paramref name="kind"/>
    /// names in <see cref="FrameKinds"/> - the first when none is named - and says that sort's title when given none.
    /// </para></summary>
    public CanvasFrameItem FrameSelection(string title = null, string kind = null)
    {
        if (Scene is not { } scene || SelectionBounds is not { } bounds) return null;

        var room = Math.Max(0, FrameMargin);
        var strip = room * 1.4;
        var sort = _graph.FrameKindOf(kind);

        // A COPY of the accent, not the accent itself: the frame's color is a thing a person changes in the panel, and
        // written into the theme's own brush that change would repaint every accent in the application.
        var frame = new CanvasFrameItem(
            new Rect(bounds.X - room, bounds.Y - room - strip, bounds.Width + room * 2, bounds.Height + room * 2 + strip),
            title ?? sort?.Title ?? Say("Comment"),
            sort?.Color?.MakeBrush() ?? SelectionBrush?.Copy())
        {
            TitleHeight = strip,
            Kind = kind ?? string.Empty
        };

        BeginEdit("Frame");
        try
        {
            // UNDER what it is about, and the scene draws in order - so it goes to the BACK. This is the whole of what
            // keeps it there: a frame left where it was made would be a sheet of color over the very nodes it is
            // drawn round.
            scene.Add(frame);
            scene.SendToBack(frame);

            Select(frame, false);
            scene.Touch();
        }
        finally
        {
            EndEdit();
        }

        return frame;
    }

    /// <summary>The nodes of a scene shown here are made, and the application's node objects followed both ways.</summary>
    protected override void OnSceneShown(ICanvasScene scene) => _graph.SetScene(scene);

    protected override void OnSceneLeft() => _graph.StopFollowing();

    protected override void OnCommandsAsk() => _comment?.RaiseCanExecuteChanged();

    protected override bool Snaps => false;

    protected override bool OnEmptyPlaneDoubleClick(Vector2<double> world) => OfferWire(null, null, world);
}
