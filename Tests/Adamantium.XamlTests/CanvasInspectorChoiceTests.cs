using System.Collections.Generic;
using Adamantium.Core.Collections;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using Adamantium.UITests.Graph;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>THE DROP-DOWN LINES OF THE INSPECTOR. A node's kind and a socket's kind are chosen from the catalogs the
/// canvas was handed, and a line offering an empty list can neither say what a node is nor change it.
/// <para>The catalogs arrive through BINDINGS on the page, which is to say AFTER the canvas has been templated and
/// its panels have taken it up - so a panel that read them once, when it was handed the canvas, reads null for ever.
/// </para></summary>
[TestFixture]
public class CanvasInspectorChoiceTests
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

    private static Theme ThemeNamed(string name) => name switch
    {
        "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
        "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
        _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
    };

    private static readonly IReadOnlyList<ICanvasNodeKind> Catalog = [new Sort("mix"), new Sort("add")];

    private static readonly IReadOnlyList<ICanvasSocketKind> Flows =
        [new Carries(string.Empty), new Carries("Number"), new Carries("Color")];

    private static void Settle(InfiniteCanvas canvas)
    {
        for (var i = 0; i < 4; i++)
        {
            TreeLoop.Of(canvas);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(canvas);
            TreeLoop.Flush(canvas);
            canvas.Measure(new Size<double>(900, 700), force: true);
            canvas.Arrange(new Rect(0, 0, 900, 700));
        }
    }

    // A CANVAS WEARING ITS OWN CHROME, with one node on it and that node selected - which is when the inspector shows
    // a node's lines at all. The catalogs come LAST, the way a page's bindings hand them over.
    private static NodeGraph WithNodeSelected()
    {
        var canvas = new NodeGraph { Scene = new CanvasScene() };

        var nodes = new TrackingCollection<ICanvasNode>();
        canvas.Nodes = nodes;

        var node = new GraphNode { Kind = "mix", Title = "Mix" };
        node.Inputs.Add(new GraphSocket { Name = "A", Kind = "Number" });
        node.Outputs.Add(new GraphSocket(GraphNode.Branches) { Name = "Out", Kind = "Color" });
        nodes.Add(node);

        TreeLoop.Of(canvas);

        canvas.ApplyCurrentTheme();
        Settle(canvas);

        foreach (var item in new List<ICanvasItem>(canvas.ItemsHere()))
        {
            if (item is ElementItem { Model: ICanvasNode } element) canvas.Select(element, false);
        }

        Settle(canvas);

        canvas.NodeKinds = Catalog;
        canvas.SocketKinds = Flows;

        Settle(canvas);

        return canvas;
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

    private static List<PropertyRow> Rows(IUIComponent within)
    {
        var found = new List<PropertyRow>();
        Gather(within, found);
        return found;
    }

    private static void Gather(IUIComponent within, List<PropertyRow> into)
    {
        if (within is PropertyRow row) into.Add(row);

        foreach (var child in within.VisualChildren)
        {
            if (child is IUIComponent visual) Gather(visual, into);
        }
    }

    private static List<PropertyRow> ChoiceRows(InfiniteCanvas canvas)
    {
        var found = new List<PropertyRow>();

        foreach (var row in Rows(Found<CanvasInspector>(canvas)))
        {
            if (row.Definition is SelectorDefinition && Equals(row.Definition.Header, "Kind")) found.Add(row);
        }

        return found;
    }

    // THE NODE'S COLOR LINE picks a color and the node keeps a paint: a gradient shows its first color, and a pick makes
    // the node's paint that one color.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void TheColorLineShowsAPaintAndWritesOne(string theme)
    {
        Use(ThemeNamed(theme));
        var canvas = WithNodeSelected();
        var node = (GraphNode)((IList<ICanvasNode>)canvas.Nodes)[0];
        node.Accent = new CanvasPaint([new CanvasPaintStop(Colors.Gold, 0), new CanvasPaintStop(Colors.Blue, 1)]);
        Settle(canvas);

        PropertyRow accent = null;
        foreach (var row in Rows(Found<CanvasInspector>(canvas)))
        {
            if (row.Definition is ColorDefinition && Equals(row.Definition.Header, "Accent")) accent = row;
        }

        Assume.That(accent, Is.Not.Null, "the node's color line is not in the inspector");

        var grid = (IUIComponent)accent;
        while (grid is not PropertyGrid) grid = (IUIComponent)grid.VisualParent;

        Assert.That(accent.Value, Is.EqualTo(Colors.Gold), "a gradient's line shows something other than its first color");

        Assert.That(((PropertyGrid)grid).Write(accent, Colors.Red), Is.True);
        Assert.That(node.Accent, Is.EqualTo((CanvasPaint)Colors.Red), "the pick never reached the node as a paint");
    }

    // The theme makes the inspector a set of sections of its own, and those it is not showing are out of its tree. Left
    // alive when it was discarded, their rows held the panel and followed the theme, and every canvas page visited stayed.
    [Test]
    public void ADiscardedInspector_DiscardsTheSectionsItWasNotShowing()
    {
        Use(new Adamantium.UI.Themes.FluentTheme.Fluent());
        var canvas = WithNodeSelected();
        var inspector = Found<CanvasInspector>(canvas);
        var stored = (CanvasInspectorSections)typeof(CanvasInspector)
            .GetField("_selectionSections", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .GetValue(inspector);
        var hidden = new List<PropertySection>();
        foreach (var set in stored.Sets)
        {
            foreach (var section in set.Sections)
            {
                if (section.VisualParent == null)
                {
                    hidden.Add(section);
                }
            }
        }

        Assume.That(hidden, Is.Not.Empty, "a node selected leaves the other kinds' sections out");

        DiscardedVisuals.PublishSubtree(canvas);
        while (TreeLoop.Discards.Drain(64) > 0) { }

        Assert.That(hidden.TrueForAll(section => section.IsDiscarded), Is.True);
    }

    // A node control goes with its canvas whole: discarded alone, its template - sockets and labels following the theme
    // - lived on, and through it the node and the canvas.
    [Test]
    public void ADiscardedCanvas_DiscardsItsNodesWithTheirTemplates()
    {
        Use(new Adamantium.UI.Themes.FluentTheme.Fluent());
        var canvas = WithNodeSelected();
        var node = Found<CanvasNode>(canvas);
        Assume.That(node, Is.Not.Null, "the canvas shows its node");
        var parts = new List<FundamentalUIComponent>();
        foreach (var child in node.VisualChildren)
        {
            if (child is FundamentalUIComponent part)
            {
                parts.Add(part);
            }
        }

        Assume.That(parts, Is.Not.Empty, "the node is templated");

        DiscardedVisuals.Publish(canvas);
        while (TreeLoop.Discards.Drain(64) > 0) { }

        Assert.That(parts.TrueForAll(part => part.IsDiscarded), Is.True);
    }

    // THE CATALOGS REACH THE PANEL, WHENEVER THEY ARRIVE. The panel is not the canvas: it is handed one by the pane
    // it rides in, and a page states its catalogs with bindings that are pushed after all of that.
    [Test]
    public void TheInspectorFollowsTheCanvassCatalogs()
    {
        Use(new Adamantium.UI.Themes.FluentTheme.Fluent());

        var canvas = WithNodeSelected();
        var inspector = Found<CanvasInspector>(canvas);

        Assert.That(inspector, Is.Not.Null, "no inspector in the canvas's own chrome");

        Assert.Multiple(() =>
        {
            Assert.That(inspector.NodeKinds, Is.SameAs(Catalog), "the node kinds never reached the panel");
            Assert.That(inspector.SocketKinds, Is.SameAs(Flows), "the socket kinds never reached the panel");
        });
    }

    // ...AND A LINE THAT CHOOSES ONE OFFERS IT. A drop-down with nothing in it cannot say what a node is, and cannot be
    // used to change it either - which is a line standing blank beside a node that plainly has a kind.
    [Test]
    public void EveryKindLineOffersTheCatalogAndShowsWhatIsSet()
    {
        Use(new Adamantium.UI.Themes.FluentTheme.Fluent());

        var canvas = WithNodeSelected();
        var rows = ChoiceRows(canvas);

        Assert.That(rows, Is.Not.Empty, "the node's lines were not built at all");

        Assert.Multiple(() =>
        {
            foreach (var row in rows)
            {
                var choice = (SelectorDefinition)row.Definition;

                Assert.That(choice.GetChoices(), Is.Not.Null, $"the line holding [{row.Value}] offers nothing");

                // ...and the drop-down built over it SHOWS what the object holds: a list nothing is picked out of
                // leaves the line standing blank beside a node that plainly has a kind.
                if (row.Editor is not DropDown drop) continue;

                Assert.That(drop.ItemsSource, Is.Not.Null, "the drop-down was left with no list");
                Assert.That(drop.SelectedItem, Is.Not.Null, $"nothing is shown for the value [{row.Value}]");
            }
        });
    }

    // PICKING THE NEXT THING follows. The canvas edits its selection IN PLACE, so a panel that hands the same list over
    // again says nothing has changed - and the rows go on showing the node that was selected first, however many more
    // are clicked after it.
    [Test]
    public void PickingAnotherNodeMovesTheLinesOntoIt()
    {
        Use(new Adamantium.UI.Themes.FluentTheme.Fluent());

        var canvas = WithNodeSelected();

        var second = new GraphNode { Kind = "add", Title = "Add" };
        second.Inputs.Add(new GraphSocket { Name = "A", Kind = "Number" });
        ((TrackingCollection<ICanvasNode>)canvas.Nodes).Add(second);

        Settle(canvas);

        foreach (var item in new List<ICanvasItem>(canvas.ItemsHere()))
        {
            if (item is ElementItem { Model: ICanvasNode node } element && ReferenceEquals(node, second))
                canvas.Select(element, false);
        }

        Settle(canvas);

        var titles = new List<PropertyRow>();

        foreach (var row in Rows(Found<CanvasInspector>(canvas)))
        {
            if (Equals(row.Definition?.Header, "Title")) titles.Add(row);
        }

        Assert.That(titles, Is.Not.Empty, "the node's title line was not built at all");

        Assert.Multiple(() =>
        {
            foreach (var row in titles)
            {
                Assert.That(row.Targets, Is.Not.Empty, "the line was never pointed at what is selected");
                Assert.That(row.Value, Is.EqualTo("Add"), "the lines stayed on the node that was selected first");
            }
        });
    }

    // FROM A NODE TO A WIRE: the node's lines leave with the node. Handed the wire first, they tried to read a node's kind
    // and title off it - one alarm per line, every time a wire was picked after a node.
    [Test]
    public void PickingAWireAfterANodeAndBack_BindsNoNodeLineToTheWire()
    {
        Use(new Adamantium.UI.Themes.FluentTheme.Fluent());

        var canvas = WithNodeSelected();
        var nodes = (TrackingCollection<ICanvasNode>)canvas.Nodes;
        var second = new GraphNode { Kind = "add", Title = "Add" };
        second.Inputs.Add(new GraphSocket { Name = "A", Kind = "Number" });
        nodes.Add(second);
        _ = new CanvasConnection(nodes[0].Outputs[0], second.Inputs[0]);
        Settle(canvas);

        ConnectionItem wire = null;
        foreach (var item in canvas.ItemsHere())
        {
            if (item is ConnectionItem found)
            {
                wire = found;
            }
        }

        Assume.That(wire, Is.Not.Null, "the wire is on the plane");

        var messages = new List<string>();
        Adamantium.UI.Core.Diagnostics.BindingTrace.Sink = messages.Add;
        try
        {
            canvas.Select(wire, false);
            Settle(canvas);

            // ...and back: the node's lines must not be handed the wire on the way in either.
            canvas.Select(canvas.ItemOf(second), false);
            Settle(canvas);
        }
        finally
        {
            Adamantium.UI.Core.Diagnostics.BindingTrace.Sink = null;
        }

        Assert.That(messages, Is.Empty);
    }

    // THE WHEEL LINE offers every mode the enum has, filled from the enum itself, and shows the one set.
    [Test]
    public void TheWheelLineOffersEveryModeAndShowsTheOneSet()
    {
        Use(new Adamantium.UI.Themes.FluentTheme.Fluent());

        var canvas = new InfiniteCanvas { Scene = new CanvasScene(), WheelMode = CanvasWheelMode.Scroll };
        TreeLoop.Of(canvas);
        canvas.ApplyCurrentTheme();
        Settle(canvas);

        PropertyRow wheel = null;
        foreach (var row in Rows(Found<CanvasInspector>(canvas)))
        {
            if (row.Definition is SelectorDefinition && Equals(row.Definition.Header, "Wheel")) wheel = row;
        }

        Assert.That(wheel, Is.Not.Null, "the canvas's lines have no wheel line");

        var offered = new List<object>();
        foreach (var mode in ((SelectorDefinition)wheel.Definition).GetChoices()) offered.Add(mode);

        Assert.Multiple(() =>
        {
            Assert.That(offered, Is.EqualTo(new object[] { CanvasWheelMode.Zoom, CanvasWheelMode.Scroll, CanvasWheelMode.None }));
            Assert.That((wheel.Editor as DropDown)?.SelectedItem, Is.EqualTo(CanvasWheelMode.Scroll));
        });
    }

    // What a socket may carry, as an application says it.
    private sealed class Carries : ICanvasSocketKind
    {
        public Carries(string kind) => Kind = kind;

        public string Kind { get; }

        public CanvasPaint Color => null;
    }

    // The application's catalog of node kinds.
    private sealed class Sort : ICanvasNodeKind
    {
        public Sort(string kind) => Kind = kind;

        public string Kind { get; }

        public string Title => Kind;

        public CanvasPaint Accent => null;

        public ICanvasNodeSpecialization Create() => new Body();

        public ICanvasNode Make()
        {
            var made = new GraphNode { Kind = Kind, Title = Title };

            made.Specialization = Create();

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
