using System;
using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>THE APPLICATION'S PANES on a canvas: placed by the canvas with its own, in the corner asked for, down at
/// the edge beside the view bar and on top of it only when too wide to stand beside it; a plain one wears no plate.
/// </summary>
[TestFixture]
public class CanvasAppPaneTests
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

    // Wide: the graph's inspector panel takes a third of it, and the plane has to be wide enough for a pane to stand
    // beside the view bar.
    private const double Wide = 1400;

    private NodeGraph Built(string theme, params CanvasPane[] panes) => Built(theme, Wide, 600, panes);

    private NodeGraph Built(string theme, double width, double height, params CanvasPane[] panes)
    {
        Use(ThemeNamed(theme));

        // With the tool rail a graph wears only when asked: the canvas's own pane in the top-left corner.
        var canvas = new NodeGraph { Width = width, Height = height, ShowsMiniMap = false, ShowsToolRail = true };
        foreach (var pane in panes) canvas.AppPanes.Add(pane);

        TreeLoop.Of(canvas);
        canvas.ApplyCurrentTheme();
        TreeLoop.Of(canvas);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(canvas);
        TreeLoop.Flush(canvas);
        Lay(canvas);

        return canvas;
    }

    private static void Lay(InfiniteCanvas canvas)
    {
        var size = new Size<double>(canvas.Width, canvas.Height);

        canvas.Measure(size);
        canvas.Arrange(new Rect(0, 0, size.Width, size.Height));
        TreeLoop.Flush(canvas);
        canvas.Measure(size);
        canvas.Arrange(new Rect(0, 0, size.Width, size.Height));
    }

    private static CanvasPane Note(CanvasPanePlacement placement, double width) => new()
    {
        Kind = CanvasPaneKind.Plain,
        Placement = placement,
        CanDrag = false,
        Content = new Border { Width = width, Height = 40 }
    };

    private static CanvasPane ViewBar(InfiniteCanvas canvas) =>
        canvas.Panes.First(pane => pane.Content is CanvasViewBar);

    [Test]
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void AnAppPane_IsPlacedWithTheCanvasOwn_DownBesideTheViewBar(string theme)
    {
        var left = Note(CanvasPanePlacement.BottomLeft, 160);
        var right = Note(CanvasPanePlacement.BottomRight, 160);
        var canvas = Built(theme, left, right);
        var bar = ViewBar(canvas).Bounds;

        Assert.Multiple(() =>
        {
            Assert.That(canvas.Panes, Does.Contain(left).And.Contain(right), "the canvas did not take the app's panes");
            Assert.That(left.Canvas, Is.SameAs(canvas), "an app pane was not told whose it is");
            Assert.That(left.Bounds.Bottom, Is.EqualTo(bar.Bottom).Within(0.5), "the left pane is not down at the edge");
            Assert.That(right.Bounds.Bottom, Is.EqualTo(bar.Bottom).Within(0.5), "the right pane is not down at the edge");
            Assert.That(left.Bounds.Right, Is.LessThan(bar.X), "the left pane runs into the view bar");
            Assert.That(right.Bounds.X, Is.GreaterThan(bar.Right), "the right pane runs into the view bar");
            Assert.That(right.Bounds.X - bar.Right, Is.EqualTo(bar.X - left.Bounds.Right).Within(1),
                "the right pane is not in the right corner, as far from the bar as the left one");
        });
    }

    [Test]
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void AnAppPaneTooWideToStandBesideTheViewBar_StandsOnTopOfIt(string theme)
    {
        var left = Note(CanvasPanePlacement.BottomLeft, 560);
        var canvas = Built(theme, left);
        var bar = ViewBar(canvas).Bounds;

        Assert.That(left.Bounds.Bottom, Is.LessThan(bar.Y), "a wide pane lies over the view bar");
    }

    [Test]
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void AnAppPaneInATopCorner_StandsThere(string theme)
    {
        var left = Note(CanvasPanePlacement.TopLeft, 160);
        var right = Note(CanvasPanePlacement.TopRight, 160);
        var canvas = Built(theme, left, right);
        var rail = canvas.Panes.First(pane => pane.Kind == CanvasPaneKind.Rail);

        Assert.Multiple(() =>
        {
            // The corner's first pane is the canvas's tool rail; the app's stacks under it, not over it.
            Assert.That(left.Bounds.Y, Is.GreaterThanOrEqualTo(rail.Bounds.Bottom), "the top-left pane lies over the rail");
            Assert.That(left.Bounds.Y - rail.Bounds.Bottom, Is.LessThan(20), "the top-left pane is not stacked under the rail");
            Assert.That(right.Bounds.Y, Is.LessThan(100), "the top-right pane is not at the top");
            Assert.That(right.Bounds.X, Is.GreaterThan(left.Bounds.Right + 400), "the top-right pane is not on the right");
            Assert.That(left.Bounds.X, Is.LessThan(100), "the top-left pane is not on the left");
        });
    }

    [Test]
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void APlainPane_WearsNoPlate(string theme)
    {
        var note = Note(CanvasPanePlacement.BottomLeft, 160);
        Built(theme, note);

        var plate = note.GetTemplateChild("PART_Plate") as Border;

        Assert.Multiple(() =>
        {
            Assert.That(plate, Is.Not.Null, "no plate part");
            Assert.That(plate?.Shadow, Is.Null, "a plain pane casts a shadow");
            Assert.That(plate?.BorderThickness, Is.EqualTo(new Thickness(0)), "a plain pane has a border");
            Assert.That(plate?.Padding, Is.EqualTo(new Thickness(0)), "a plain pane is padded");
            Assert.That(note.Bounds.Width, Is.EqualTo(160).Within(0.5), "a plain pane is wider than what is in it");
        });
    }

    // A bottom pane lifted over the view bar takes that height from the pane above it too: on a short canvas the tool
    // rail, which scrolls what does not fit, stops above the lifted pane instead of running into it.
    [Test]
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void ALiftedPane_IsKeptClearOfThePaneAboveIt(string theme)
    {
        var lifted = Note(CanvasPanePlacement.BottomLeft, 560);
        var canvas = Built(theme, Wide, 300, lifted);
        var rail = canvas.Panes.First(pane => pane.Kind == CanvasPaneKind.Rail);

        Assert.Multiple(() =>
        {
            Assert.That(lifted.Bounds.Bottom, Is.LessThan(ViewBar(canvas).Bounds.Y), "the pane was not lifted");
            Assert.That(rail.Bounds.Bottom, Is.LessThanOrEqualTo(lifted.Bounds.Y + 0.5),
                "the rail runs into the lifted pane under it");
        });
    }

    // Adding one pane leaves the others where they are in the layer - taken out and put back, a pane being typed in
    // would lose the keyboard - and goes where it stands in the collection.
    [Test]
    public void AnAppPaneAdded_LeavesTheOthersInPlace()
    {
        var first = Note(CanvasPanePlacement.BottomLeft, 160);
        var canvas = Built("Fluent", first);
        var layer = (CanvasChromeLayer)canvas.GetTemplateChild("PART_Chrome");
        var removed = 0;
        layer.Children.CollectionChanged += (_, e) =>
        {
            if (e.OldItems != null) removed += e.OldItems.Count;
        };

        var second = Note(CanvasPanePlacement.BottomLeft, 160);
        canvas.AppPanes.Insert(0, second);
        Lay(canvas);

        Assert.Multiple(() =>
        {
            Assert.That(removed, Is.Zero, "a pane already shown was taken out of the layer");
            Assert.That(layer.Children.IndexOf(second), Is.LessThan(layer.Children.IndexOf(first)),
                "the new pane is not where it stands in the collection");
            Assert.That(second.Bounds.Bottom, Is.GreaterThan(first.Bounds.Bottom),
                "the corner does not stack them in the collection's order");
        });
    }

    // A pane that followed the selection, hidden while nothing was selected, shows again once placed in a corner.
    [Test]
    public void APaneNoLongerFollowingTheSelection_ShowsAgain()
    {
        var note = Note(CanvasPanePlacement.BottomLeft, 160);
        var canvas = Built("Fluent", note);

        note.Placement = CanvasPanePlacement.Selection;
        Lay(canvas);
        Assert.That(note.Visibility, Is.EqualTo(Visibility.Collapsed), "with nothing selected it still shows");

        note.Placement = CanvasPanePlacement.BottomLeft;
        Lay(canvas);
        Assert.That(note.Visibility, Is.EqualTo(Visibility.Visible), "put back in a corner, it stays hidden");
    }

    [Test]
    public void AnAppPaneTakenAway_LeavesTheCanvas()
    {
        var note = Note(CanvasPanePlacement.BottomLeft, 160);
        var canvas = Built("Fluent", note);

        canvas.AppPanes.Remove(note);
        Lay(canvas);

        Assert.Multiple(() =>
        {
            Assert.That(canvas.Panes, Does.Not.Contain(note), "the canvas still places a pane taken away");
            Assert.That(note.VisualParent, Is.Null, "a pane taken away is still in the canvas");
        });

        canvas.AppPanes.Add(note);
        Lay(canvas);

        Assert.That(canvas.Panes, Does.Contain(note), "a pane put back is not placed");
    }
}
