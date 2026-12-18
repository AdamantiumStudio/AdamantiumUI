using System.Collections.Generic;
using System.Linq;
using Adamantium.Core.Collections;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UITests.Graph;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>THE NODE PALETTE, on the graph panel's second tab. A gesture turns the panel to it; a kind dragged out of it
/// onto the plane is the answer, and its node stands where it was let go.</summary>
[TestFixture]
public class CanvasPaletteTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    private void Use(Theme theme)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);

        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;

        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static readonly IReadOnlyList<ICanvasNodeKind> Catalog = [new Sort("mix", "Blend"), new Sort("add", "Blend")];

    private static void Settle(Window window)
    {
        for (var i = 0; i < 6; i++)
        {
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            TreeLoop.Flush(window);
        }
    }

    private static T Found<T>(IUIComponent within) where T : class
    {
        if (within is T wanted) return wanted;

        foreach (var child in within.VisualChildren)
        {
            if (child is IUIComponent visual && Found<T>(visual) is { } deep) return deep;
        }

        return null;
    }

    // A KIND IS DRAGGED OUT, NOT CLICKED: a click on a row only selects it; the row carries its kind, and the kind let go
    // over the plane stands where it was let go.
    [Test]
    public void AKindDroppedOnThePlaneStandsWhereItWasLetGoUnderFluent() =>
        DroppedKindStands(new Adamantium.UI.Themes.FluentTheme.Fluent());

    [Test]
    public void AKindDroppedOnThePlaneStandsWhereItWasLetGoUnderGraphite() =>
        DroppedKindStands(new Adamantium.UI.Themes.GraphiteTheme.Graphite());

    [Test]
    public void AKindDroppedOnThePlaneStandsWhereItWasLetGoUnderMacOs() =>
        DroppedKindStands(new Adamantium.UI.Themes.MacOsTheme.MacOs());

    private void DroppedKindStands(Theme theme)
    {
        Use(theme);

        var canvas = new NodeGraph
        {
            Scene = new CanvasScene(),
            NodeKinds = Catalog
        };

        var nodes = new TrackingCollection<ICanvasNode>();
        canvas.Nodes = nodes;

        var window = new Window { Width = 900, Height = 600, Content = canvas };
        Settle(window);

        Assert.That(canvas.AskForNode(new Vector2<double>(120, 80)), Is.True, "the palette would not open at all");

        Settle(window);

        var palette = Found<CanvasNodePalette>(canvas);

        Assert.That(palette, Is.Not.Null, "no palette in the canvas's own chrome");

        var tree = Found<TreeView>(palette);

        Assert.That(tree, Is.Not.Null, "the palette has no list of kinds");

        // WHAT A CLICK ON A ROW LEAVES BEHIND: the row is selected, and nothing is put down.
        tree.SelectedItem = Catalog[0];

        Settle(window);

        Assert.That(nodes, Is.Empty, "a click on a kind put a node on the plane");

        var row = RowOf(tree, Catalog[0]);
        var section = RowOf(tree, tree.ItemsSource.Cast<object>().First());

        Assert.Multiple(() =>
        {
            Assert.That(row != null && DragDrop.GetAllowDrag(row), Is.True, "the kind's row cannot be dragged");
            Assert.That(row == null ? null : DragDrop.GetDragData(row), Is.SameAs(Catalog[0]),
                "the kind's row carries something else");
            Assert.That(section != null && DragDrop.GetAllowDrag(section), Is.False,
                "a section can be dragged out as if it were a kind");
        });

        var plane = Named(canvas, "PART_Viewport");
        var spot = new Vector2<double>(300, 200);

        // Nothing but a kind of its own is taken: anything else is refused, not moved out of where it came from - and
        // left unhandled, for a command on the plane to answer.
        var foreign = Raise(plane, DragDropEvents.DragOverEvent, "a file", spot);
        var stranger = Raise(plane, DragDropEvents.DragOverEvent, new Sort("lerp", "Blend"), spot);

        // A drag over a target INSIDE the plane is that target's: the plane neither answers it nor puts a node down.
        var inner = Named(canvas, "PART_Layers");
        DragDrop.SetAllowDrop((AdamantiumComponent)inner, true);
        var nested = Raise(inner, DragDropEvents.DragOverEvent, Catalog[0], spot);
        var nestedDrop = Raise(inner, DragDropEvents.DropEvent, Catalog[0], spot);
        DragDrop.SetAllowDrop((AdamantiumComponent)inner, false);

        // A pane standing on the plane is not the plane: a node let go over the map would land hidden under it.
        var map = Named(canvas, "PART_MiniMap");
        var overMap = Raise(map, DragDropEvents.DragOverEvent, Catalog[0], spot);
        var droppedOnMap = Raise(map, DragDropEvents.DropEvent, Catalog[0], spot);

        Assert.Multiple(() =>
        {
            Assert.That(foreign.Effects, Is.EqualTo(DragDropEffects.None), "the plane takes what is no kind");
            Assert.That(foreign.Handled, Is.False, "the plane closes what is no kind to everyone else");
            Assert.That(stranger.Effects, Is.EqualTo(DragDropEffects.None), "the plane takes a kind it has no node for");
            Assert.That(nested.Handled, Is.False, "the plane answers a drag over a target inside it");
            Assert.That(nested.Effects, Is.EqualTo(DragDropEffects.Move), "the plane overrides a target inside it");
            Assert.That(nestedDrop.Handled, Is.False, "the plane takes a drop on a target inside it");
            Assert.That(overMap.Effects, Is.EqualTo(DragDropEffects.None), "the plane takes a kind over the map");
            Assert.That(droppedOnMap.Handled, Is.False, "the plane takes a drop on the map");
            Assert.That(nodes, Is.Empty, "a kind let go over a target inside the plane or over the map put a node down");
        });

        var over = Raise(plane, DragDropEvents.DragOverEvent, Catalog[0], spot);
        var drop = Raise(plane, DragDropEvents.DropEvent, Catalog[0], spot);

        Settle(window);

        var world = canvas.ScreenToWorld(spot);

        Assert.Multiple(() =>
        {
            Assert.That(DragDrop.GetAllowDrop((AdamantiumComponent)plane), Is.True,
                "the graph did not mark its plane a drop target - its template does not say so");
            Assert.That(over.Effects, Is.EqualTo(DragDropEffects.Copy), "the plane does not take the kind as a copy");
            Assert.That(drop.Handled, Is.True, "the drop went past the plane");
            Assert.That(nodes, Has.Count.EqualTo(1), "the kind let go over the plane put no node down");
            Assert.That(nodes.Count == 1 ? new Vector2<double>(nodes[0].Left, nodes[0].Top) : default,
                Is.EqualTo(world), "the node does not stand where the kind was let go");
            Assert.That(IsShown(palette), Is.True, "the list went away after one drop");
        });
    }

    private static DragDropEventArgs Raise(IUIComponent target, RoutedEvent routedEvent, object carried,
        Vector2<double> at)
    {
        var args = new DragDropEventArgs(new DataPackage(carried), null, at) { RoutedEvent = routedEvent };
        ((IObservableComponent)target).RaiseEvent(args);
        return args;
    }

    private static TreeViewItem RowOf(IUIComponent within, object item)
    {
        if (within is TreeViewItem row && ReferenceEquals(row.DataContext, item)) return row;

        foreach (var child in within.VisualChildren)
        {
            if (child is IUIComponent visual && RowOf(visual, item) is { } deep) return deep;
        }

        return null;
    }

    // THE PANEL'S TWO TABS ARE ALWAYS THERE: open, as the tabs over its content; folded, as the strip's buttons, each
    // opening the panel on itself.
    [Test]
    public void TheTwoTabsAreThereOpenAndFoldedUnderFluent() => TabsStay(new Adamantium.UI.Themes.FluentTheme.Fluent());

    [Test]
    public void TheTwoTabsAreThereOpenAndFoldedUnderGraphite() =>
        TabsStay(new Adamantium.UI.Themes.GraphiteTheme.Graphite());

    [Test]
    public void TheTwoTabsAreThereOpenAndFoldedUnderMacOs() => TabsStay(new Adamantium.UI.Themes.MacOsTheme.MacOs());

    private void TabsStay(Theme theme)
    {
        Use(theme);

        var canvas = new NodeGraph
        {
            Scene = new CanvasScene(),
            NodeKinds = Catalog,
            Nodes = new TrackingCollection<ICanvasNode>()
        };

        var window = new Window { Width = 900, Height = 600, Content = canvas };
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(IsShown(Part(canvas, "InspectorTab")), Is.True, "the open panel has no Inspector tab");
            Assert.That(IsShown(Part(canvas, "AddTab")), Is.True, "the open panel has no Add tab");
            Assert.That(canvas.InspectorFace, Is.EqualTo(CanvasInspectorFace.Properties));
        });

        canvas.IsInspectorOpen = false;
        Settle(window);

        var addTab = Part(canvas, "FoldedAddTab") as Adamantium.UI.Controls.Primitives.ButtonBase;
        Assert.That(addTab, Is.Not.Null, "the folded strip has no Add tab");

        Assert.Multiple(() =>
        {
            Assert.That(IsShown(Part(canvas, "FoldedInspectorTab")), Is.True, "the folded strip lost the Inspector tab");
            Assert.That(IsShown(addTab), Is.True, "the folded strip lost the Add tab");
        });

        addTab.PerformClick();
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(canvas.IsInspectorOpen, Is.True, "the folded tab did not open the panel");
            Assert.That(canvas.InspectorFace, Is.EqualTo(CanvasInspectorFace.Nodes), "a graph's Add tab opens on its nodes");
            Assert.That(IsShown(Found<CanvasNodePalette>(canvas)), Is.True, "the Add tab does not show the list of kinds");
        });
    }

    // The application's own content takes the Inspector tab while something is selected, in place of the canvas's page
    // for it; with nothing selected the tab shows the canvas's own settings. The tab stays the Inspector.
    [Test]
    public void TheApplicationsContentTakesTheInspectorTabWhileSomethingIsSelected()
    {
        Use(new Adamantium.UI.Themes.FluentTheme.Fluent());

        var own = new Adamantium.UI.Controls.Text.TextBlock { Text = "own" };
        var canvas = new NodeGraph
        {
            Scene = new CanvasScene(),
            NodeKinds = Catalog,
            Nodes = new TrackingCollection<ICanvasNode>(),
            InspectorContent = own
        };

        var window = new Window { Width = 900, Height = 600, Content = canvas };
        Settle(window);

        // Collapsed, the content's presenter does not take it in at all, so what is shown is read off the panel.
        var inspector = Found<CanvasInspector>(canvas);
        var tool = Named(canvas, "PART_Tool");
        Assert.That(tool, Is.Not.Null, "the theme has no page for the canvas's settings");
        Assert.Multiple(() =>
        {
            Assert.That(inspector.OwnContentFace, Is.Not.EqualTo(Visibility.Visible),
                "the application's content shows with nothing selected");
            Assert.That(IsShown(tool), Is.True, "the canvas's settings are not shown with nothing selected");
        });

        var made = canvas.Place(Catalog[0]);
        canvas.SelectMany([canvas.ItemOf(made)], false);
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(IsShown(own) && own.VisualParent != null, Is.True,
                "the application's content is not on the Inspector tab for a node");
            Assert.That(IsShown(tool), Is.False, "the canvas's settings show beside it");
            Assert.That(inspector.Header, Is.Null, "the canvas names the node over the content");
        });

        canvas.ClearSelection();
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(inspector.OwnContentFace, Is.Not.EqualTo(Visibility.Visible),
                "the application's content stays once nothing is selected");
            Assert.That(IsShown(tool), Is.True, "the canvas's settings do not come back once nothing is selected");
        });
    }

    // THE LAYERS | NODES BUTTONS ARE EACH PANEL'S OWN. They stand in the Add tab's content, which is not in the visual
    // tree when the panel's template is applied; they are still its parts, so their group is that panel's alone.
    [Test]
    public void EachPanelsLayersAndNodesAreItsOwn()
    {
        Use(new Adamantium.UI.Themes.FluentTheme.Fluent());

        NodeGraph Graph() => new()
        {
            Width = 900,
            Scene = new CanvasScene(),
            NodeKinds = Catalog,
            Nodes = new TrackingCollection<ICanvasNode>()
        };

        var first = Graph();
        var second = Graph();
        var both = new Adamantium.UI.Controls.Panels.StackPanel { Orientation = Adamantium.UI.Core.Controls.Orientation.Horizontal };
        both.Children.Add(first);
        both.Children.Add(second);

        var window = new Window { Width = 1800, Height = 600, Content = both };
        Settle(window);

        first.ShowInspector(CanvasInspectorFace.Layers);
        second.ShowInspector(CanvasInspectorFace.Layers);
        Settle(window);

        var nodes = Faces(first)[1];
        Assert.That(nodes.TemplatedParent, Is.SameAs(Found<CanvasInspector>(first)),
            "a part in a tab's content does not know the panel it belongs to");

        nodes.PerformClick();
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(first.InspectorFace, Is.EqualTo(CanvasInspectorFace.Nodes), "the button did not turn its panel");
            Assert.That(second.InspectorFace, Is.EqualTo(CanvasInspectorFace.Layers), "the other panel was turned too");
            Assert.That(Faces(second)[0].IsChecked, Is.True, "the other panel's Layers button was unchecked");
        });
    }

    // A panel's Layers and Nodes buttons, in that order.
    private static RadioButton[] Faces(IUIComponent canvas)
    {
        var faces = Named(canvas, "AddFaces");
        Assert.That(faces, Is.Not.Null, "the Add tab has no Layers | Nodes buttons");

        var buttons = new List<RadioButton>();
        foreach (var child in faces.VisualChildren)
        {
            if (child is RadioButton button) buttons.Add(button);
        }

        return buttons.ToArray();
    }

    // The one element of the canvas's look with this automation id.
    private static IUIComponent Part(IUIComponent within, string id)
    {
        if (AutomationProperties.GetAutomationId(within) == id) return within;

        foreach (var child in within.VisualChildren)
        {
            if (child is IUIComponent visual && Part(visual, id) is { } deep) return deep;
        }

        return null;
    }

    private static IUIComponent Named(IUIComponent within, string name)
    {
        if (within is Adamantium.UI.Core.Controls.UIComponent { Name: { } called } && called == name) return within;

        foreach (var child in within.VisualChildren)
        {
            if (child is IUIComponent visual && Named(visual, name) is { } deep) return deep;
        }

        return null;
    }

    // Neither it nor anything it is in is collapsed.
    private static bool IsShown(IUIComponent element)
    {
        for (var at = element; at != null; at = at.VisualParent as IUIComponent)
        {
            if (at.Visibility != Visibility.Visible) return false;
        }

        return element != null;
    }

    // THE HALF BELOW THE LIST, on its own: placing a kind straight on the canvas has to put the node down. This is what
    // tells a broken drag from a broken placement.
    [Test]
    public void PlacingAKindDirectlyPutsTheNodeDown()
    {
        Use(new Adamantium.UI.Themes.FluentTheme.Fluent());

        var canvas = new NodeGraph
        {
            Scene = new CanvasScene(),
            NodeKinds = Catalog
        };

        var nodes = new TrackingCollection<ICanvasNode>();
        canvas.Nodes = nodes;

        var window = new Window { Width = 900, Height = 600, Content = canvas };
        Settle(window);

        canvas.AskForNode(new Vector2<double>(120, 80));
        Settle(window);

        var made = canvas.Place(Catalog[0]);
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(nodes, Has.Count.EqualTo(1), "the canvas itself did not put the node down");
            Assert.That(made, Is.SameAs(nodes.FirstOrDefault()), "the node put down is not the one handed back");
        });
    }

    // A wire let go over empty plane, answered by a kind whose first input is of another sort: it goes into the next.
    [Test]
    public void AWireAnsweredByAKind_GoesIntoTheFirstSocketItFits()
    {
        Use(new Adamantium.UI.Themes.FluentTheme.Fluent());

        var mixed = new Sort("mixed", "Blend", "notes", "sound");
        var canvas = new NodeGraph { Scene = new CanvasScene(), NodeKinds = new ICanvasNodeKind[] { mixed } };
        var nodes = new TrackingCollection<ICanvasNode>();
        canvas.Nodes = nodes;

        var source = new GraphNode { Kind = "mix", Title = "mix" };
        source.Outputs.Add(new GraphSocket { Name = "Out", Kind = "sound" });
        nodes.Add(source);

        var window = new Window { Width = 900, Height = 600, Content = canvas };
        Settle(window);

        var item = canvas.ItemOf(source);
        canvas.OfferWire(item, ((CanvasNode)item.Element).OutputPins[0], new Vector2<double>(320, 80));
        Settle(window);

        canvas.Place(mixed);
        Settle(window);

        var made = nodes[1];
        Assert.Multiple(() =>
        {
            Assert.That(made.Inputs[0].Connections, Is.Empty, "a wire of sound went into notes");
            Assert.That(made.Inputs[1].Connections, Has.Count.EqualTo(1), "the wire that asked for the node was lost");
        });
    }

    // What was typed to narrow the list goes in one press of the field's own clear button.
    [Test]
    public void TheSearchClearsByTheFieldsOwnButtonUnderMacOs() => SearchClears(new Adamantium.UI.Themes.MacOsTheme.MacOs());

    [Test]
    public void TheSearchClearsByTheFieldsOwnButtonUnderFluent() =>
        SearchClears(new Adamantium.UI.Themes.FluentTheme.Fluent());

    [Test]
    public void TheSearchClearsByTheFieldsOwnButtonUnderGraphite() =>
        SearchClears(new Adamantium.UI.Themes.GraphiteTheme.Graphite());

    private void SearchClears(Theme theme)
    {
        Use(theme);

        var canvas = new NodeGraph
        {
            Scene = new CanvasScene(),
            NodeKinds = Catalog,
            Nodes = new TrackingCollection<ICanvasNode>()
        };

        var window = new Window { Width = 900, Height = 600, Content = canvas };
        Settle(window);

        Assert.That(canvas.AskForNode(new Vector2<double>(120, 80)), Is.True, "the palette would not open at all");
        Settle(window);

        var palette = Found<CanvasNodePalette>(canvas);
        Assert.That(palette, Is.Not.Null, "no palette in the canvas's own chrome");

        palette.Search = "mix";
        Settle(window);

        var field = Found<Adamantium.UI.Controls.Text.TextBox>(palette);
        var clear = field?.GetTemplateChild("PART_ClearButton") as Adamantium.UI.Controls.Primitives.ButtonBase;
        Assert.That(clear, Is.Not.Null, "the field draws its own clear button");
        Assert.That(clear.Visibility, Is.EqualTo(Visibility.Visible), "what was typed can be cleared");
        Assert.That(clear.ToolTip, Is.EqualTo(Adamantium.UI.Themes.Localization.CanvasStrings.ClearSearch));

        clear.PerformClick();
        Settle(window);

        Assert.That(palette.Search, Is.Empty);
    }

    private sealed class Sort : ICanvasNodeKind
    {
        private readonly string[] _inputs;

        public Sort(string kind, string group, params string[] inputs)
        {
            Kind = kind;
            Group = group;
            _inputs = inputs;
        }

        public string Kind { get; }

        public string Title => Kind;

        public string Group { get; }

        public CanvasPaint Accent => null;

        public ICanvasNodeSpecialization Create() => new Body();

        public ICanvasNode Make()
        {
            var made = new GraphNode { Kind = Kind, Title = Title };

            if (_inputs.Length == 0) made.Specialization = Create();
            foreach (var input in _inputs) made.Inputs.Add(new GraphSocket { Name = input, Kind = input });

            return made;
        }
    }

    private sealed class Body : ICanvasNodeSpecialization
    {
        public void Shape(ICanvasNode node)
        {
            GraphNode.Fit(node.Inputs, 1, "In");
            GraphNode.Fit(node.Outputs, 1, "Out");
        }
    }
}
