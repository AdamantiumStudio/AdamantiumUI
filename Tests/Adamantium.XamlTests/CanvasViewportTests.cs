using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The part of a canvas's template the plane is looked at through: a template that stands something beside
/// the plane names it <c>PART_Viewport</c>, and the camera, the screen points and the chrome are all measured in it.
/// </summary>
[TestFixture]
public class CanvasViewportTests
{
    private const double WindowWidth = 1000;
    private const double WindowHeight = 700;
    private const double Beside = 200;

    private const string Namespaces =
        "xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\"";

    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    private void UseFluent()
    {
        Theme theme = new Adamantium.UI.Themes.FluentTheme.Fluent();
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        ((FakeContext)_app.UIContext).ThemeEngine = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static InfiniteCanvas CreateCanvasWithStripBeside()
    {
        var result = AumlLoader.Load(
            $"<InfiniteCanvas {Namespaces}><InfiniteCanvas.Template><ControlTemplate TargetType=\"InfiniteCanvas\">" +
            $"<Grid ColumnDefinitions=\"{Beside},*\"><Border/>" +
            "<Grid x:Name=\"PART_Viewport\" Grid.Column=\"1\"><Grid x:Name=\"PART_Layers\"/>" +
            "<CanvasFrontLayer x:Name=\"PART_Front\"/><CanvasChromeLayer x:Name=\"PART_Chrome\"/></Grid>" +
            "</Grid></ControlTemplate></InfiniteCanvas.Template></InfiniteCanvas>");
        Assert.That(result.Root, Is.InstanceOf<InfiniteCanvas>(), string.Join(" | ", result.Diagnostics));
        return (InfiniteCanvas)result.Root;
    }

    [Test]
    public void AViewportPart_IsWhatThePlaneIsLookedAtThrough()
    {
        UseFluent();
        var canvas = CreateCanvasWithStripBeside();
        canvas.Scene = new CanvasScene();
        Lay(canvas);

        Assert.Multiple(() =>
        {
            Assert.That(canvas.ViewportElement, Is.Not.SameAs(canvas), "the template's viewport was not taken");
            Assert.That(canvas.ViewportSize.Width, Is.EqualTo(WindowWidth - Beside).Within(0.5));
            Assert.That(canvas.ViewportSize.Height, Is.EqualTo(WindowHeight).Within(0.5));
            Assert.That(canvas.ViewportOrigin.X, Is.EqualTo(Beside).Within(0.5), "the viewport's place in the canvas");
            Assert.That(canvas.UsableBounds.Width, Is.EqualTo(WindowWidth - Beside).Within(0.5),
                "the usable room reached under the strip beside the plane");
            Assert.That(canvas.Offset.X, Is.EqualTo((WindowWidth - Beside) / 2).Within(0.5),
                "the world's origin did not start in the middle of the viewport");
        });
    }

    // The viewport cuts what it holds whatever the template says: beside a strip of the template's own, a drawing wider
    // than the view went over the strip.
    [Test]
    public void AViewportPart_CutsWhatItHolds_AtItsEdge()
    {
        UseFluent();
        var canvas = CreateCanvasWithStripBeside();
        canvas.Scene = new CanvasScene();
        Lay(canvas);

        Assert.That(((Adamantium.UI.Core.Controls.UIComponent)canvas.ViewportElement).ClipToBounds, Is.True,
            "the viewport lets what it holds out over the strip beside it");
    }

    [Test]
    public void ACanvasWithoutAViewportPart_IsItsOwnViewport()
    {
        UseFluent();
        var canvas = (InfiniteCanvas)AumlLoader.Load(
            $"<InfiniteCanvas {Namespaces}><InfiniteCanvas.Template><ControlTemplate TargetType=\"InfiniteCanvas\">" +
            "<Grid x:Name=\"PART_Layers\"/></ControlTemplate></InfiniteCanvas.Template></InfiniteCanvas>").Root;
        canvas.Scene = new CanvasScene();
        Lay(canvas);

        Assert.Multiple(() =>
        {
            Assert.That(canvas.ViewportElement, Is.SameAs(canvas));
            Assert.That(canvas.ViewportSize.Width, Is.EqualTo(WindowWidth).Within(0.5));
            Assert.That(canvas.ViewportOrigin, Is.EqualTo(Vector2<double>.Zero));
        });
    }

    // A toolbar docked along the top grows as wide as it needs; a pane in a top corner starts below it rather than
    // standing over it.
    [Test]
    public void APaneInATopCornerStartsBelowTheBarDockedAlongTheTop()
    {
        UseFluent();
        var canvas = new InfiniteCanvas { Scene = new CanvasScene() };
        TreeLoop.Of(canvas);
        canvas.ApplyCurrentTheme();
        var window = Lay(canvas);
        var corner = canvas.GetTemplateChild("PART_ToolRail") as CanvasPane;
        var bar = canvas.GetTemplateChild("PART_MiniMap") as CanvasPane;
        Assert.That(corner, Is.Not.Null, "the chrome carries no tool rail");
        Assert.That(bar, Is.Not.Null, "the chrome carries no map pane");
        corner.IsWanted = true;
        corner.IsNeeded = true;
        corner.Placement = CanvasPanePlacement.TopRight;
        bar.IsWanted = true;
        bar.IsNeeded = true;
        bar.Placement = CanvasPanePlacement.TopCenter;
        bar.IsDocked = true;
        Relay(window, canvas);

        var layer = corner.Layer;
        Assert.That(corner.Bounds.Y, Is.EqualTo(layer.PaneInset.Top + bar.RenderSize.Height + layer.PaneGap).Within(0.5),
            "the corner's pane stood over the bar along the top");
    }

    // A bar has no handles - it is moved by its background - unless it asks for its grip, as a wide toolbar does.
    [Test]
    public void ABarAskingForItsGrip_ShowsTheHandles_AndOneThatDoesNot_HidesThem()
    {
        UseFluent();
        var canvas = new InfiniteCanvas { Scene = new CanvasScene() };
        TreeLoop.Of(canvas);
        canvas.ApplyCurrentTheme();
        var window = Lay(canvas);
        var bar = canvas.GetTemplateChild("PART_ViewBar") as CanvasPane;
        Assert.That(bar, Is.Not.Null, "the chrome carries no view bar");
        var handles = bar.GetTemplateChild("PART_Handles") as IUIComponent;
        Assert.That(handles, Is.Not.Null, "the pane's template has no handles");
        var hiddenBefore = handles.Visibility;

        bar.ShowsGrip = true;
        Relay(window, canvas);

        Assert.Multiple(() =>
        {
            Assert.That(hiddenBefore, Is.EqualTo(Visibility.Collapsed), "a bar shows handles it did not ask for");
            Assert.That(handles.Visibility, Is.EqualTo(Visibility.Visible), "the bar asking for its grip has no handles");
        });
    }

    // A centered bar folded to its grip leaves the grip where it stood, under the pointer that folded it, rather than
    // drawing it in to the middle; opened again, the bar is where it was.
    [Test]
    public void ACenteredBarFoldedToItsGrip_LeavesTheGripWhereItStood()
    {
        UseFluent();
        var canvas = new InfiniteCanvas { Scene = new CanvasScene() };
        TreeLoop.Of(canvas);
        canvas.ApplyCurrentTheme();
        var window = Lay(canvas);
        var bar = canvas.GetTemplateChild("PART_ViewBar") as CanvasPane;
        Assert.That(bar, Is.Not.Null, "the chrome carries no view bar");
        bar.ShowsGrip = true;
        Relay(window, canvas);
        var open = bar.Bounds;

        bar.IsOpen = false;
        Relay(window, canvas);
        var folded = bar.Bounds;
        bar.IsOpen = true;
        Relay(window, canvas);

        Assert.Multiple(() =>
        {
            Assert.That(bar.Placement, Is.AnyOf(CanvasPanePlacement.TopCenter, CanvasPanePlacement.BottomCenter),
                "the view bar is not centered");
            Assert.That(folded.Width, Is.LessThan(open.Width), "folded, the bar kept its width");
            Assert.That(folded.X, Is.EqualTo(open.X).Within(0.5), "folded, the grip moved");
            Assert.That(bar.Bounds.X, Is.EqualTo(open.X).Within(0.5), "opened again, the bar moved");
        });
    }

    // The scroll bars run along the viewport's own edges, not along the room the docked panes leave: a docked bar at the
    // bottom stands above the horizontal one, and nothing of the plane shows past either.
    [Test]
    public void ScrollBars_RunAlongTheViewportsEdges_AndDockedPanesStandAboveThem()
    {
        UseFluent();
        var result = AumlLoader.Load(
            $"<InfiniteCanvas {Namespaces} PlaneBounds=\"0,0,4000,4000\"><InfiniteCanvas.Template>" +
            "<ControlTemplate TargetType=\"InfiniteCanvas\">" +
            "<Grid x:Name=\"PART_Viewport\"><Grid x:Name=\"PART_Layers\"/><CanvasFrontLayer x:Name=\"PART_Front\"/>" +
            "<ScrollBar x:Name=\"PART_HorizontalScrollBar\" Orientation=\"Horizontal\" VerticalAlignment=\"Bottom\" Visibility=\"Collapsed\"/>" +
            "<ScrollBar x:Name=\"PART_VerticalScrollBar\" Orientation=\"Vertical\" HorizontalAlignment=\"Right\" Visibility=\"Collapsed\"/>" +
            "<CanvasChromeLayer x:Name=\"PART_Chrome\" PaneInset=\"8\">" +
            "<CanvasPane x:Name=\"Docked\" Placement=\"BottomCenter\" Kind=\"Bar\" IsDocked=\"True\">" +
            "<Border Width=\"200\" Height=\"30\"/></CanvasPane></CanvasChromeLayer></Grid>" +
            "</ControlTemplate></InfiniteCanvas.Template></InfiniteCanvas>");
        Assert.That(result.Root, Is.InstanceOf<InfiniteCanvas>(), string.Join(" | ", result.Diagnostics));
        var canvas = (InfiniteCanvas)result.Root;
        canvas.Scene = new CanvasScene();
        canvas.Scale = 1;
        Lay(canvas);

        var across = (ScrollBar)canvas.GetTemplateChild("PART_HorizontalScrollBar");
        var down = (ScrollBar)canvas.GetTemplateChild("PART_VerticalScrollBar");
        var docked = (CanvasPane)canvas.GetTemplateChild("Docked");

        Assert.Multiple(() =>
        {
            Assert.That(across.Visibility, Is.EqualTo(Visibility.Visible), "the plane overflows across");
            Assert.That(down.Visibility, Is.EqualTo(Visibility.Visible), "the plane overflows down");
            Assert.That(across.Bounds.Bottom, Is.EqualTo(WindowHeight).Within(0.5), "the horizontal bar hangs off the bottom");
            Assert.That(across.Bounds.X, Is.EqualTo(0).Within(0.5), "the horizontal bar does not start at the left edge");
            Assert.That(across.Bounds.Right, Is.EqualTo(down.Bounds.X).Within(0.5), "the horizontal bar runs under the vertical one");
            Assert.That(down.Bounds.Right, Is.EqualTo(WindowWidth).Within(0.5), "the vertical bar hangs off the right edge");
            Assert.That(down.Bounds.Y, Is.EqualTo(0).Within(0.5), "the vertical bar does not start at the top");
            Assert.That(down.Bounds.Bottom, Is.EqualTo(across.Bounds.Y).Within(0.5), "the vertical bar runs into the horizontal one");
            Assert.That(docked.Bounds.Bottom, Is.EqualTo(across.Bounds.Y - 8).Within(0.5),
                "the docked pane does not stand its inset above the horizontal bar");        });
    }

    private static Window Lay(InfiniteCanvas canvas)
    {
        var window = new Window { Width = WindowWidth, Height = WindowHeight, Content = canvas };
        Relay(window, canvas);
        return window;
    }

    private static void Relay(Window window, InfiniteCanvas canvas)
    {
        // Laid out at the window's size first, as the test means it: the window's frame around it would take a pixel.
        TreeLoop.Of(window);
        canvas.Measure(new Size<double>(WindowWidth, WindowHeight), force: true);
        canvas.Arrange(new Rect(0, 0, WindowWidth, WindowHeight));
        for (var pass = 0; pass < 3; pass++)
        {
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            TreeLoop.Flush(window);
            canvas.Measure(new Size<double>(WindowWidth, WindowHeight), force: true);
            canvas.Arrange(new Rect(0, 0, WindowWidth, WindowHeight));
        }
    }
}
