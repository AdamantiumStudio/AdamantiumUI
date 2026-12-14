using System.Collections.Generic;
using Adamantium.Core.Collections;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Resources;
using Adamantium.UITests.Graph;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>THE NODE PALETTE, on the graph panel's second tab. A gesture turns the panel to it and it is ANSWERED BY
/// PICKING: choosing a kind is the whole of the answer, so the node has to be on the plane the moment one is chosen.
/// </summary>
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

    // PICKING A KIND PUTS THE NODE DOWN. The list's selection is the answer the gesture was waiting for, and the whole
    // path - tree selection, the canvas's PickedKind, the catalog's Make - has to carry it.
    [Test]
    public void PickingAKindPutsThatNodeOnThePlane()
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

        Assert.That(canvas.AskForNode(new Vector2<double>(120, 80)), Is.True, "the palette would not open at all");

        Settle(window);

        var palette = Found<CanvasNodePalette>(canvas);

        Assert.That(palette, Is.Not.Null, "no palette in the canvas's own chrome");

        var tree = Found<TreeView>(palette);

        Assert.That(tree, Is.Not.Null, "the palette has no list of kinds");

        // WHAT A CLICK ON A ROW LEAVES BEHIND, and nothing else: the row is selected, and everything after that is the
        // control's own business.
        tree.SelectedItem = Catalog[0];

        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(nodes, Has.Count.EqualTo(1), "picking a kind put no node on the plane");
            Assert.That(IsShown(palette), Is.True, "the list went away after one pick");
        });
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

    // The application's own content takes the Inspector tab, under its own name, in place of the canvas's pages.
    [Test]
    public void TheApplicationsContentTakesTheInspectorTab()
    {
        Use(new Adamantium.UI.Themes.FluentTheme.Fluent());

        var own = new Adamantium.UI.Controls.Text.TextBlock { Text = "own" };
        var canvas = new NodeGraph
        {
            Scene = new CanvasScene(),
            NodeKinds = Catalog,
            Nodes = new TrackingCollection<ICanvasNode>(),
            InspectorContent = own,
            InspectorHeader = "Node"
        };

        var window = new Window { Width = 900, Height = 600, Content = canvas };
        Settle(window);

        var tool = Named(canvas, "PART_Tool");

        Assert.Multiple(() =>
        {
            Assert.That(IsShown(own), Is.True, "the application's content is not on the Inspector tab");
            Assert.That(tool == null || !IsShown(tool), Is.True, "the canvas's own pages show beside it");
            Assert.That(IsShown(Named(canvas, "OwnWord")), Is.True, "the tab is not called what the application said");
            Assert.That(IsShown(Named(canvas, "InspectorWord")), Is.False, "the theme's word shows over the given one");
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

    // THE HALF BELOW THE LIST, on its own: writing the answer straight into the canvas has to put the node down. This
    // is what tells a broken binding from a broken placement.
    [Test]
    public void AnsweringTheCanvasDirectlyPutsTheNodeDown()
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

        canvas.PickedKind = Catalog[0];
        Settle(window);

        Assert.That(nodes, Has.Count.EqualTo(1), "the canvas itself did not put the node down");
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
        public Sort(string kind, string group)
        {
            Kind = kind;
            Group = group;
        }

        public string Kind { get; }

        public string Title => Kind;

        public string Group { get; }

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
