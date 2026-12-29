using System;
using System.Runtime.InteropServices;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry.Shapes;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Diagnostics;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

// A control that starts drawing is patched over what is drawn before it and under what is drawn after it, whichever
// batch either is drawn by: the patched frame equals a full walk.
[TestFixture]
[Category("Gpu")]
public class NewcomerOrderRenderTests
{
    private const int Dim = 128;

    private static readonly string[] Kinds =
    [
        "Rectangle", "Ellipse", "Polygon", "GradientRectangle", "GradientEllipse", "GradientPolygon", "Pattern",
        "Fractal", "Material", "Geometry", "GradientGeometry", "PatternGeometry", "Line", "Text"
    ];

    private OffscreenTestRenderer _renderer;
    private TestControl _stage;
    private VisualRoot _root;
    private int _opsAdded;   // by the newcomer

    [SetUp]
    public void NewStage()
    {
        FrameTrace.Enabled = true;   // so a refusal names itself in the failure message
        var device = GpuTestDevice.Device;
        _renderer = new OffscreenTestRenderer(device, new RenderUnitFactory(device, new GlyphsOnlyResourceFactory()), Dim, Dim)
        {
            ClearColor = Colors.Black
        };
        _stage = Placed(new Rect(0, 0, Dim, Dim));
        _root = new VisualRoot(_stage, Dim, Dim);
    }

    [TearDown]
    public void DisposeStage()
    {
        _renderer.Dispose();
        FrameTrace.Enabled = false;
    }

    private static TestControl Placed(Rect bounds) =>
        new() { Bounds = bounds, RenderSize = new Size<double>(bounds.Width, bounds.Height) };

    private TestControl AddEmpty(Rect bounds)
    {
        var control = Placed(bounds);
        _stage.Add(control);
        return control;
    }

    private TestControl AddRectangle(Brush brush, Rect bounds)
    {
        var control = AddEmpty(bounds);
        Fill(control, brush);
        return control;
    }

    private static void Fill(TestControl control, Brush brush)
    {
        var size = control.RenderSize;
        control.RenderAction = s => s.DrawRectangle(brush, new Rect(0, 0, size.Width, size.Height));
    }

    private static GradientStopCollection Stops() => [new GradientStop(Colors.Blue, 0), new GradientStop(Colors.Yellow, 1)];

    private IUIComponent AddShape(string kind, Rect bounds)
    {
        if (kind == "Text")
        {
            var text = new TextBlock { Text = "MWM", Foreground = Brushes.Yellow, FontSize = 22 };
            _stage.Add(text);
            text.Measure(new Size<double>(bounds.Width, bounds.Height));
            text.Arrange(bounds);
            return text;
        }

        var control = AddEmpty(bounds);
        var box = new Rect(0, 0, bounds.Width, bounds.Height);
        control.RenderAction = s => _ = kind switch
        {
            "Rectangle" => s.DrawRectangle(Brushes.Blue, box),
            "Ellipse" => s.DrawEllipse(box, Brushes.Blue, 0, 360, EllipseType.Sector),
            "Polygon" => s.DrawRegularPolygon(Brushes.Blue, box, 6),
            "GradientRectangle" => s.DrawRectangle(new LinearGradientBrush(Stops()), box),
            "GradientEllipse" => s.DrawEllipse(box, new LinearGradientBrush(Stops()), 0, 360, EllipseType.Sector),
            "GradientPolygon" => s.DrawRegularPolygon(new LinearGradientBrush(Stops()), box, 6),
            "Pattern" => s.DrawRectangle(Checkers(), box),
            "Fractal" => s.DrawRectangle(new FractalBrush(), box),
            "Material" => s.DrawRectangle(new MaterialBrush(), box),
            "Geometry" => s.DrawGeometry(Brushes.Blue, new RectangleGeometry(box)),
            "GradientGeometry" => s.DrawGeometry(new LinearGradientBrush(Stops()), new RectangleGeometry(box)),
            "PatternGeometry" => s.DrawGeometry(Checkers(), new RectangleGeometry(box)),
            "Line" => s.DrawLine(new Vector2<double>(2, 20), new Vector2<double>(bounds.Width - 2, 20), new Pen(Brushes.Blue, 8)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        };
        return control;
    }

    private static PatternBrush Checkers() =>
        new() { Pattern = PatternType.Checkerboard, Color1 = Colors.Blue, Color2 = Colors.Yellow, CellSize = 6 };

    private void Draw()
    {
        Assert.That(_renderer.RenderFrame(_root), Is.True, "off-screen frame must render");
        TreeLoop.MarksOf(_root).Clear();
    }

    private byte[] Pixels()
    {
        using var image = _renderer.RenderTarget.ResolveTexture.ToImage();
        var bytes = new byte[(int)image.TotalSizeInBytes];
        Marshal.Copy(image.DataPointer, bytes, 0, bytes.Length);
        return bytes;
    }

    private static int DifferingPixels(byte[] a, byte[] b)
    {
        var count = 0;
        for (var i = 0; i < a.Length; i += 4)
        {
            if (a[i] != b[i] || a[i + 1] != b[i + 1] || a[i + 2] != b[i + 2] || a[i + 3] != b[i + 3]) count++;
        }

        return count;
    }

    private void AssertAppearsAsAWalkDrawsIt(TestControl newcomer, bool patched = true)
    {
        Draw();
        var before = Pixels();
        var opsBefore = _renderer.Cache.RecordedOpCount;
        Fill(newcomer, Brushes.Red);
        newcomer.Invalidate();
        Draw();
        var appeared = Pixels();
        _opsAdded = _renderer.Cache.RecordedOpCount - opsBefore;

        Assert.That(DifferingPixels(before, appeared), Is.Not.Zero, "the newcomer is drawn");
        Assert.That(_renderer.Cache.LastFrameReplayed, Is.EqualTo(patched), $"patched or walked: {FrameTrace.Refuser}");
        AssertDrawnAsAWalkDrawsIt();
    }

    private void AssertDrawnAsAWalkDrawsIt()
    {
        var drawn = Pixels();
        Assert.That(_renderer.Cache.LayersDescribeTheStream(out var why), Is.True, why);

        TreeLoop.MarksOf(_root).MarkStructural();
        Draw();
        Assert.That(_renderer.Cache.LastFrameReplayed, Is.False, "the reference frame has to actually walk");
        Assert.That(DifferingPixels(drawn, Pixels()), Is.Zero, "the patched frame is what a walk draws");
    }

    // The clip of what follows ends the batch, long after the shape was drawn.
    [TestCaseSource(nameof(Kinds))]
    public void OverAShape_WhoseBatchEndedLater(string kind)
    {
        AddShape(kind, new Rect(0, 0, 60, 40));
        var newcomer = AddEmpty(new Rect(20, 0, 60, 40));
        AddRectangle(Brushes.Green, new Rect(0, 60, 40, 40)).ClipToBounds = true;

        AssertAppearsAsAWalkDrawsIt(newcomer);
    }

    [TestCaseSource(nameof(Kinds))]
    public void UnderAShape_WhoseBatchBeganLater(string kind)
    {
        AddRectangle(Brushes.Green, new Rect(0, 60, 40, 40));
        var newcomer = AddEmpty(new Rect(20, 0, 60, 40));
        AddShape(kind, new Rect(0, 0, 60, 40));

        AssertAppearsAsAWalkDrawsIt(newcomer);
    }

    // One batch holds both shapes, so it is cut between them - or, as a flush of meshes cannot be, the frame is walked.
    [TestCaseSource(nameof(Kinds))]
    public void BetweenTwoShapes_OfOneBatch(string kind)
    {
        AddShape(kind, new Rect(0, 0, 60, 40));
        var newcomer = AddEmpty(new Rect(20, 0, 80, 40));
        AddShape(kind, new Rect(64, 0, 60, 40));

        AssertAppearsAsAWalkDrawsIt(newcomer, patched: !kind.EndsWith("Geometry"));
    }

    // The rectangles are flushed before the shapes, the later one too: no place is over the shape and under it, so the
    // frame is walked. A line and a material come after a flush of the background they are over.
    [TestCaseSource(nameof(Kinds))]
    public void BetweenShapes_OverABackground(string kind)
    {
        AddRectangle(Brushes.Gray, new Rect(0, 0, Dim, 50));
        AddShape(kind, new Rect(0, 0, 50, 40));
        var newcomer = AddEmpty(new Rect(20, 0, 60, 40));
        AddRectangle(Brushes.Green, new Rect(60, 10, 10, 10));

        AssertAppearsAsAWalkDrawsIt(newcomer, patched: kind is "Rectangle" or "Line" or "Material");
    }

    private TestControl AddShadowed(Rect bounds)
    {
        var pane = AddRectangle(Brushes.Green, bounds);
        pane.Shadow = new Shadow { BlurRadius = 16, Spread = 6, Color = Colors.White, Opacity = 1 };
        return pane;
    }

    // It meets the shadow alone, which reaches past the pane's own box.
    [Test]
    public void OverAShadow()
    {
        AddShadowed(new Rect(20, 20, 30, 30));
        var newcomer = AddEmpty(new Rect(54, 20, 30, 30));
        AddRectangle(Brushes.Blue, new Rect(0, 90, 40, 30));

        AssertAppearsAsAWalkDrawsIt(newcomer);
    }

    [Test]
    public void UnderAShadow()
    {
        AddRectangle(Brushes.Blue, new Rect(0, 90, 40, 30));
        var newcomer = AddEmpty(new Rect(54, 20, 30, 30));
        AddShadowed(new Rect(20, 20, 30, 30));

        AssertAppearsAsAWalkDrawsIt(newcomer);
    }

    // Both shadows are drawn before both panes: no place is over the first pane and under the second one's shadow.
    [Test]
    public void BetweenTwoShadowedPanes()
    {
        AddShadowed(new Rect(10, 20, 30, 30));
        var newcomer = AddEmpty(new Rect(30, 20, 60, 30));
        AddShadowed(new Rect(80, 20, 30, 30));

        AssertAppearsAsAWalkDrawsIt(newcomer, patched: false);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void BesideACopyOfACloned(bool over)
    {
        var newcomer = over ? null : AddEmpty(new Rect(50, 0, 30, 30));
        var cloned = AddRectangle(Brushes.Blue, new Rect(0, 0, 20, 30));
        cloned.RenderClones =
        [
            Matrix4x4F.Identity, Matrix4x4.CreateTranslation<float>(40, 0, 0), Matrix4x4.CreateTranslation<float>(90, 0, 0)
        ];
        newcomer ??= AddEmpty(new Rect(50, 0, 30, 30));
        AddRectangle(Brushes.Green, new Rect(0, 60, 40, 40)).ClipToBounds = true;

        AssertAppearsAsAWalkDrawsIt(newcomer);
    }

    // Its shadow is drawn before the rectangle the newcomer covers, but it meets neither.
    [Test]
    public void OverAShape_BesideADistantShadowedPane()
    {
        AddRectangle(Brushes.Blue, new Rect(0, 0, 30, 30));
        var newcomer = AddEmpty(new Rect(20, 0, 30, 30));
        AddShadowed(new Rect(80, 80, 20, 20));

        AssertAppearsAsAWalkDrawsIt(newcomer);
    }

    // The control's third draw covers its second, so its rectangles are one run of slots in two batches.
    [Test]
    public void OverAControl_DrawnInTwoBatches()
    {
        var control = AddEmpty(new Rect(0, 0, 60, 40));
        control.RenderAction = s =>
        {
            s.DrawRectangle(Brushes.Blue, new Rect(0, 0, 60, 40));
            s.DrawEllipse(new Rect(0, 0, 60, 40), Brushes.Green, 0, 360, EllipseType.Sector);
            s.DrawRectangle(Brushes.Yellow, new Rect(10, 10, 50, 20));
        };
        var newcomer = AddEmpty(new Rect(20, 0, 60, 40));
        AddRectangle(Brushes.Gray, new Rect(70, 10, 20, 20));

        AssertAppearsAsAWalkDrawsIt(newcomer);
    }

    // A control that is hidden keeps its place in the batch: what appears meanwhile is under it once it is shown again.
    [Test]
    public void UnderAControl_HiddenMeanwhile()
    {
        AddRectangle(Brushes.Blue, new Rect(0, 0, 60, 40));
        var newcomer = AddEmpty(new Rect(20, 0, 60, 40));
        var hidden = AddRectangle(Brushes.Green, new Rect(50, 10, 50, 20));
        AddRectangle(Brushes.Gray, new Rect(0, 90, 20, 20));
        Draw();

        hidden.RenderAction = null;
        hidden.Invalidate();
        Draw();
        Fill(newcomer, Brushes.Red);
        newcomer.Invalidate();
        Draw();
        Fill(hidden, Brushes.Green);
        hidden.Invalidate();
        Draw();

        AssertDrawnAsAWalkDrawsIt();
    }

    // What moved since the frame was walked is where it is now, not where its batch was recorded.
    [Test]
    public void InAPanel_MovedSinceItsWalk()
    {
        var panel = AddEmpty(new Rect(0, 0, 60, 60));
        var transform = new Transform();
        panel.RenderTransform = transform;
        var highlights = new TestControl[2];
        for (var row = 0; row < 2; row++)
        {
            var backdrop = Placed(new Rect(0, row * 30, 60, 30));
            panel.Add(backdrop);
            Fill(backdrop, Brushes.Blue);
            highlights[row] = Placed(new Rect(0, row * 30, 60, 30));
            panel.Add(highlights[row]);
            var mark = Placed(new Rect(10, row * 30 + 5, 20, 20));
            mark.RenderAction = s => s.DrawEllipse(new Rect(0, 0, 20, 20), Brushes.Yellow, 0, 360, EllipseType.Sector);
            panel.Add(mark);
        }

        Draw();
        transform.TranslateX = 64;
        transform.TranslateY = 64;
        Draw();
        Assert.That(_renderer.Cache.LastFrameReplayed, Is.True, $"the move is replayed: {FrameTrace.Refuser}");

        AssertAppearsAsAWalkDrawsIt(highlights[1]);
    }

    // A row's highlight: the texts before it are not under it, so their batch stays whole.
    [Test]
    public void UnderItsOwnRow_AfterOtherRows_LeavesTheTextsWhole()
    {
        AddRectangle(Brushes.Gray, new Rect(0, 0, Dim, Dim));
        TestControl highlight = null;
        for (var row = 0; row < 4; row++)
        {
            var backdrop = AddEmpty(new Rect(0, row * 30, Dim, 30));
            if (row == 2) highlight = backdrop;
            AddShape("Text", new Rect(4, row * 30, 100, 30));
        }

        AssertAppearsAsAWalkDrawsIt(highlight);

        Assert.That(_opsAdded, Is.EqualTo(1), "its own draw alone: nothing is cut for it");
    }

    // The frame begins with a layer, whose opening flushes before anything is drawn; the second walk must begin as the
    // first did.
    [Test]
    public void OverAShape_AfterALayer_InASecondWalk()
    {
        AddRectangle(Brushes.Green, new Rect(0, 90, 20, 20)).IsLayer = true;
        AddRectangle(Brushes.Gray, new Rect(0, 0, 40, 40));
        AddShape("Text", new Rect(0, 0, 60, 40));
        AddShape("Ellipse", new Rect(0, 0, 60, 40));
        var newcomer = AddEmpty(new Rect(20, 0, 60, 40));
        AddRectangle(Brushes.Green, new Rect(0, 60, 40, 20)).ClipToBounds = true;
        Draw();
        TreeLoop.MarksOf(_root).MarkStructural();

        AssertAppearsAsAWalkDrawsIt(newcomer);
    }

    // It appeared where nothing was; the rectangle that slides under it later is still ranked before it. A shadow far away
    // is a batch of its own, drawn before the rectangles.
    [TestCase(false)]
    [TestCase(true)]
    public void OverARectangle_ThatSlidesUnderItLater(bool withADistantShadow)
    {
        var transform = new Transform();
        AddRectangle(Brushes.Blue, new Rect(0, 0, 30, 30)).RenderTransform = transform;
        var newcomer = AddEmpty(new Rect(60, 0, 30, 30));
        AddRectangle(Brushes.Gray, new Rect(0, 90, 20, 20));
        if (withADistantShadow) AddShadowed(new Rect(80, 80, 20, 20));
        Draw();
        Fill(newcomer, Brushes.Red);
        newcomer.Invalidate();
        Draw();
        transform.TranslateX = 45;
        Draw();
        Assert.That(_renderer.Cache.LastFrameReplayed, Is.True, $"the move is replayed: {FrameTrace.Refuser}");

        AssertDrawnAsAWalkDrawsIt();
    }

    // The first of the control's two batches is written again elsewhere; the second stays where it was.
    [Test]
    public void OverAControl_DrawnInTwoBatches_OneOfThemMoved()
    {
        var neighbor = AddRectangle(Brushes.Gray, new Rect(0, 90, 20, 20));
        var control = AddEmpty(new Rect(0, 0, 60, 40));
        control.RenderAction = s =>
        {
            s.DrawRectangle(Brushes.Blue, new Rect(0, 0, 60, 40));
            s.DrawEllipse(new Rect(0, 0, 60, 40), Brushes.Green, 0, 360, EllipseType.Sector);
            s.DrawRectangle(Brushes.Yellow, new Rect(10, 10, 50, 20));
        };
        var newcomer = AddEmpty(new Rect(20, 0, 60, 40));
        AddRectangle(Brushes.Gray, new Rect(70, 10, 20, 20));
        Draw();
        neighbor.RenderAction = s =>
        {
            for (var i = 0; i < 6; i++) s.DrawRectangle(Brushes.Gray, new Rect(i * 3, 0, 2, 20));
        };
        neighbor.Invalidate();
        Draw();
        Assert.That(_renderer.Cache.LastFrameReplayed, Is.True, $"the neighbor is patched: {FrameTrace.Refuser}");

        AssertAppearsAsAWalkDrawsIt(newcomer);
    }

    // A pane with a soft edge draws its shadow apart from its layer: what it begins to draw belongs in the layer.
    [Test]
    public void ASoftEdgedPane_ThatDrewNothing()
    {
        AddRectangle(Brushes.Gray, new Rect(0, 0, Dim, 60));
        var pane = AddEmpty(new Rect(20, 20, 60, 60));
        pane.SoftEdge = 8;
        pane.Add(new TestControl
        {
            Bounds = new Rect(10, 10, 20, 20), RenderSize = new Size<double>(20, 20),
            RenderAction = s => s.DrawRectangle(Brushes.Blue, new Rect(0, 0, 20, 20))
        });

        Draw();
        Fill(pane, Brushes.Red);
        pane.Invalidate();
        Draw();

        AssertDrawnAsAWalkDrawsIt();
    }

    // Each copy shows it, and a splice draws one.
    [Test]
    public void InsideACloned()
    {
        var cloned = AddRectangle(Brushes.Blue, new Rect(0, 0, 30, 30));
        var newcomer = Placed(new Rect(5, 5, 10, 10));
        cloned.Add(newcomer);
        cloned.RenderClones = [Matrix4x4F.Identity, Matrix4x4.CreateTranslation<float>(40, 0, 0)];

        AssertAppearsAsAWalkDrawsIt(newcomer, patched: false);
    }
}
