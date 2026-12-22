using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.FX;
using Adamantium.UI.Rendering;
using Adamantium.UI.Rendering.Payloads;
using Adamantium.UI.Rendering.RenderUnits;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

// Render units built against a real device (no presenter), asserting CPU-side state; [Category("Gpu")] for filtering.
[TestFixture]
[Category("Gpu")]
public class GpuRenderUnitTests
{
    private IGraphicsDevice _device;
    private UIBasicEffect _effect;
    private readonly StubResourceFactory _resourceFactory = new();
    private readonly List<RenderUnitContext> _contexts = [];

    private static readonly Rect BoxA = new Rect(0, 0, 10, 10);
    private static readonly Rect BoxB = new Rect(0, 0, 40, 40);

    // The device is shared with every other GPU fixture (see GpuTestDevice) - a second one in the same process is a fatal
    // test-host crash.
    [OneTimeSetUp]
    public void CreateDevice()
    {
        _device = GpuTestDevice.Device;
        _effect = new UIBasicEffect(_device);
    }

    private static RectanglePayload Rect(Brush brush, Rect box, Pen pen) =>
        new RectanglePayload(brush, box, new CornerRadius(0), pen);

    // The rect batch is switched off here so units build their per-unit renderers, which these tests are about.
    [SetUp]
    public void KeepTheBatchOutOfIt() => RectBatchCollector.Enabled = false;

    [TearDown]
    public void GiveTheBatchBack() => RectBatchCollector.Enabled = true;

    // Each context holds its own copy of the effect; left alone, every one stays on the device until the run ends.
    [TearDown]
    public void FreeContexts()
    {
        foreach (var context in _contexts)
        {
            context.Dispose();
        }

        _contexts.Clear();
    }

    [OneTimeTearDown]
    public void FreeEffect() => _effect?.Dispose();

    private static RectanglePayload Unbatched(Brush brush, Rect box, Pen pen) =>
        new RectanglePayload(brush, box, new CornerRadius(0), pen);

    private static IDrawCommand Command(object payload, float opacity = 1f)
    {
        var component = new TestControl();
        var renderData = new RenderData(opacity, Matrix4x4F.Identity, false, default);
        return new Adamantium.UI.Rendering.DrawCommand(component, component.RenderId, payload, renderData);
    }

    // Bundles the per-test render services into the RenderUnitContext every unit now takes. A fresh GpuBufferManager
    // per unit is fine - it's a lightweight context and each component owns/disposes its own rented handles.
    private RenderUnitContext Ctx(UIBasicEffect ui, StrokeEffect stroke = null)
    {
        var context = new RenderUnitContext(_device, _resourceFactory, ui, stroke, null, new GpuBufferManager(_device));
        _contexts.Add(context);
        return context;
    }

    // A unit with no stroke effect: its fill alone is what these tests are about.
    private RectangleRenderUnit NewRectUnit(RectanglePayload payload) =>
        new RectangleRenderUnit(Command(payload), Ctx((UIBasicEffect)_effect.Clone()));

    [Test]
    public void Pen_Added_BuildsStroke()
    {
        var unit = new RectangleRenderUnit(Command(Unbatched(Brushes.Red, BoxA, pen: null)),
            Ctx((UIBasicEffect)_effect.Clone(), new StrokeEffect(_device)));
        Assert.That(unit.StrokeRenderer, Is.Null, "no pen -> no stroke");

        unit.UpdateWithDrawCommand(Command(Unbatched(Brushes.Red, BoxA, new Pen(Brushes.Black, 2))));
        Assert.That(unit.StrokeRenderer, Is.Not.Null, "pen added must build a stroke (the #7 fix)");
    }

    [Test]
    public void Stroke_AnyBrush_DrawsOnGpu_NoCpuStroke()
    {
        // Every brush is painted along the GPU ribbon - patterns, noise, pictures, and a flat color for the rest - so a
        // stroke is never tessellated on the CPU.
        var strokeEffect = new StrokeEffect(_device);
        Brush[] brushes =
        [
            new PatternBrush(), new NoiseBrush(), new FractalBrush(), new InkBrush(), new CanvasGridBrush(),
            new MaterialBrush(),
        ];
        foreach (var brush in brushes)
        {
            var unit = new RectangleRenderUnit(Command(Unbatched(Brushes.Red, BoxB, new Pen(brush, 2))),
                Ctx((UIBasicEffect)_effect.Clone(), strokeEffect));
            Assert.That(unit.StrokeRenderer, Is.InstanceOf<GpuStrokeRenderComponent>(), brush.GetType().Name);
        }
    }

    [Test]
    public void FittedDashes_FitAgain_WhenTheContourResizes_OrThePatternChanges()
    {
        // A closed square with its dashes fitted: a whole number of periods goes round at every size and every pattern,
        // the stroke updated in place - not left stretched for the old length.
        var strokeEffect = new StrokeEffect(_device);
        Pen Fitted(double on, double off) => new(Brushes.Black, 2, dashStrokeArray: [on, off], fitDashesToContour: true);
        var unit = new RectangleRenderUnit(Command(Unbatched(Brushes.Red, BoxA, Fitted(7, 5))),
            Ctx((UIBasicEffect)_effect.Clone(), strokeEffect));
        var stroke = (GpuStrokeRenderComponent)unit.StrokeRenderer;
        Assert.That(stroke.DashScaleOf(0), Is.EqualTo(40.0 / 36.0).Within(1e-4), "a 40 round, three periods of 12");

        unit.UpdateWithDrawCommand(Command(Unbatched(Brushes.Red, BoxB, Fitted(7, 5))));
        Assert.That(unit.StrokeRenderer, Is.SameAs(stroke), "a resize updates in place");
        Assert.That(stroke.DashScaleOf(0), Is.EqualTo(160.0 / 156.0).Within(1e-4), "a 160 round, thirteen periods of 12");

        unit.UpdateWithDrawCommand(Command(Unbatched(Brushes.Red, BoxB, Fitted(10, 10))));
        Assert.That(unit.StrokeRenderer, Is.SameAs(stroke), "another pattern of as many entries repoints");
        Assert.That(stroke.DashScaleOf(0), Is.EqualTo(1.0).Within(1e-4), "a 160 round, eight periods of 20");
    }

    [Test]
    public void FittedDashesInWindowUnits_FitInThem_AndAgainUnderAZoom()
    {
        // A pen in the window's units fits its pattern to the contour's length in those units: at 1.3x the 160 round is
        // 208 long in the window, seventeen periods of 12 - and back at 1x, thirteen again.
        var strokeEffect = new StrokeEffect(_device);
        var pen = new Pen(Brushes.Black, 2, dashStrokeArray: [7, 5], fitDashesToContour: true)
            { ThicknessUnit = PenThicknessUnit.Window };
        var unit = new RectangleRenderUnit(Command(Unbatched(Brushes.Red, BoxB, pen)),
            Ctx((UIBasicEffect)_effect.Clone(), strokeEffect));
        var stroke = (GpuStrokeRenderComponent)unit.StrokeRenderer;

        stroke.RenderData ??= new RenderData(1f, Matrix4x4F.Identity, false, default);
        stroke.RenderData.TransformMatrix = Matrix4x4.CreateScale<float>(1.3f, 1.3f, 1f);
        stroke.PreRender();
        Assert.That(stroke.DashScaleOf(0), Is.EqualTo(208.0 / 204.0).Within(1e-3), "fitted in the window's units");

        stroke.RenderData.TransformMatrix = Matrix4x4F.Identity;
        stroke.PreRender();
        Assert.That(stroke.DashScaleOf(0), Is.EqualTo(160.0 / 156.0).Within(1e-3), "fitted again as the zoom went back");
    }

    [Test]
    public void Stroke_BrushMappingChange_Repoints_NoRebuild()
    {
        var strokeEffect = new StrokeEffect(_device);
        var unit = new RectangleRenderUnit(Command(Unbatched(Brushes.Red, BoxB, new Pen(new PatternBrush(), 4))),
            Ctx((UIBasicEffect)_effect.Clone(), strokeEffect));
        var stroke = unit.StrokeRenderer;

        // How the brush is laid on is read where it is drawn: the same ribbon, laid along the line now.
        unit.UpdateWithDrawCommand(Command(Unbatched(Brushes.Red, BoxB,
            new Pen(new PatternBrush(), 4) { BrushMapping = PenBrushMapping.Along })));
        Assert.That(unit.StrokeRenderer, Is.SameAs(stroke), "a brush mapping change must repoint, not rebuild");
    }

    [Test]
    public void ARing_KeepsItsHole_WhenItsSweepChanges()
    {
        var box = new Rect(0, 0, 100, 100);
        EllipsePayload Ring(double sweep) =>
            new(Brushes.Red, box, 270, sweep, EllipseType.Sector, null) { RingThickness = 10 };
        var batched = EllipseBatchCollector.Enabled;
        EllipseBatchCollector.Enabled = false;
        try
        {
            var unit = new EllipseRenderUnit(Command(Ring(270)), Ctx((UIBasicEffect)_effect.Clone()));
            Assert.That(unit.GeometryRenderer, Is.Not.Null, "off the batch, it builds its own body");

            unit.UpdateWithDrawCommand(Command(Ring(180)));

            var nearest = unit.GeometryRenderer.Mesh.Points.Min(p => Math.Sqrt((p.X - 50) * (p.X - 50) + (p.Y - 50) * (p.Y - 50)));
            Assert.That(nearest, Is.GreaterThan(39), "the band's inside stays empty");
            Assert.DoesNotThrow(() => unit.UpdateWithDrawCommand(Command(Ring(0))), "swept through nothing");
        }
        finally
        {
            EllipseBatchCollector.Enabled = batched;
        }
    }

    // A ring's band was cut from a sector by a boolean that shares the sectors' radial edges: at some sweeps it never
    // finished (from 295 degrees on), at others it filled the hole and left the band empty (45, 135). Built as the
    // outline it is, the band covers what lies between the arcs within the sweep, and nothing else.
    [TestCase(22.0)]
    [TestCase(100.0)]
    public void ARingsBand_CoversTheBand_AndNothingElse_AtEverySweep(double size)
    {
        const double thickness = 2;
        var box = new Rect(0, 0, size, size);
        var batched = EllipseBatchCollector.Enabled;
        EllipseBatchCollector.Enabled = false;
        var wrong = new List<string>();
        try
        {
            foreach (var sweep in new[] { 1.0, 45, 92, 135, 180, 270, 295, 297, 299, 330, 359, 360 })
            {
                var payload = new EllipsePayload(Brushes.Red, box, 0, sweep, EllipseType.Sector, null) { RingThickness = thickness };
                var unit = new EllipseRenderUnit(Command(payload), Ctx((UIBasicEffect)_effect.Clone()));
                var mesh = unit.GeometryRenderer.Mesh;
                var misses = 0;
                for (var y = 0.25; y < size; y += size / 60)
                {
                    for (var x = 0.25; x < size; x += size / 60)
                    {
                        if (RingSays(x, y, size, thickness, sweep) is { } inBand && CoveredByMesh(mesh, x, y) != inBand)
                        {
                            misses++;
                        }
                    }
                }

                if (misses > 0)
                {
                    wrong.Add($"{sweep} deg: {misses} points");
                }
            }
        }
        finally
        {
            EllipseBatchCollector.Enabled = batched;
        }

        Assert.That(wrong, Is.Empty);
    }

    // Whether a point is in the band - between the circles, within the sweep clockwise from 0 - or null for one too
    // near an edge for a tessellated arc to be held to it.
    private static bool? RingSays(double x, double y, double size, double thickness, double sweep)
    {
        var r = size / 2;
        var (dx, dy) = (x - r, y - r);
        var distance = Math.Sqrt(dx * dx + dy * dy);
        var angle = (Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360;
        var margin = size / 40;
        var angleMargin = margin / Math.Max(distance, 1) * 180 / Math.PI;
        if (Math.Abs(distance - r) < margin || Math.Abs(distance - (r - thickness)) < margin)
        {
            return null;
        }

        if (sweep < 360 && (angle < angleMargin || Math.Abs(angle - sweep) < angleMargin || angle > 360 - angleMargin))
        {
            return null;
        }

        return distance < r && distance > r - thickness && (sweep >= 360 || angle <= sweep);
    }

    private static bool CoveredByMesh(Mesh mesh, double x, double y)
    {
        var points = mesh.Points;
        var indices = mesh.Indices;
        var count = indices is { Length: > 0 } ? indices.Length : points.Length;
        for (var i = 0; i + 2 < count; i += 3)
        {
            var (a, b, c) = indices is { Length: > 0 }
                ? (points[indices[i]], points[indices[i + 1]], points[indices[i + 2]])
                : (points[i], points[i + 1], points[i + 2]);
            var d1 = (x - b.X) * (a.Y - b.Y) - (a.X - b.X) * (y - b.Y);
            var d2 = (x - c.X) * (b.Y - c.Y) - (b.X - c.X) * (y - c.Y);
            var d3 = (x - a.X) * (c.Y - a.Y) - (c.X - a.X) * (y - a.Y);
            if (!((d1 < 0 || d2 < 0 || d3 < 0) && (d1 > 0 || d2 > 0 || d3 > 0)))
            {
                return true;
            }
        }

        return false;
    }

    [Test]
    public void Stroke_UniformOnlyPenChange_Repoints_NoRebuild()
    {
        // Real StrokeEffect -> the GPU stroke path (GpuStrokeRenderComponent), where TryRepoint lives.
        var strokeEffect = new StrokeEffect(_device);
        var unit = new RectangleRenderUnit(Command(Unbatched(Brushes.Red, BoxB, new Pen(Brushes.Black, 2))),
            Ctx((UIBasicEffect)_effect.Clone(), strokeEffect));
        var stroke = unit.StrokeRenderer;
        Assert.That(stroke, Is.InstanceOf<GpuStrokeRenderComponent>(), "solid pen + StrokeEffect -> GPU stroke");

        // Thickness is a GPU uniform; buffer sizes don't change -> the SAME component is repointed, no per-frame realloc
        // (the stroke-animation optimization: dash offset / thickness / color / trim all take this path).
        unit.UpdateWithDrawCommand(Command(Unbatched(Brushes.Red, BoxB, new Pen(Brushes.Black, 7))));
        Assert.That(unit.StrokeRenderer, Is.SameAs(stroke), "thickness-only pen change must repoint, not rebuild");

        // A join change resizes the corner fans -> the buffer sizes differ, so it must rebuild (new component).
        unit.UpdateWithDrawCommand(Command(Unbatched(Brushes.Red, BoxB, new Pen(Brushes.Black, 7, penLineJoin: PenLineJoin.Round))));
        Assert.That(unit.StrokeRenderer, Is.Not.SameAs(stroke), "join change resizes buffers -> must rebuild");
    }

    [Test]
    public void Stroke_GradientPen_DrawsOnGpu_AndRepointsToSolid()
    {
        // A gradient stroke is colored in the pixel shader along the same ribbon - not tessellated on the CPU into a
        // mesh nothing could paint.
        var strokeEffect = new StrokeEffect(_device);
        var gradient = new LinearGradientBrush(new GradientStopCollection(
            [new GradientStop(new Color(255, 0, 0), 0), new GradientStop(new Color(0, 0, 255), 1)]));
        var unit = new RectangleRenderUnit(Command(Unbatched(Brushes.Red, BoxB, new Pen(gradient, 2))),
            Ctx((UIBasicEffect)_effect.Clone(), strokeEffect));
        var stroke = unit.StrokeRenderer;
        Assert.That(stroke, Is.InstanceOf<GpuStrokeRenderComponent>(), "gradient pen + StrokeEffect -> GPU stroke");

        // The brush is read where it is drawn, so turning the gradient solid keeps the same component.
        unit.UpdateWithDrawCommand(Command(Unbatched(Brushes.Red, BoxB, new Pen(Brushes.Black, 2))));
        Assert.That(unit.StrokeRenderer, Is.SameAs(stroke), "gradient -> solid pen must repoint, not rebuild");
    }

    [Test]
    public void Resize_GpuStroke_SameTopology_UpdatesInPlace_NoRebuild()
    {
        // Real StrokeEffect -> the GPU stroke path. A rectangle keeps its corner topology across sizes, so a resize
        // rewrites the stroke's points into the reused buffers (TryUpdateGeometry) instead of building a new component
        // (and a new allocation) every frame - the resize/animation fast path the buffer-reuse work added.
        var strokeEffect = new StrokeEffect(_device);
        var unit = new RectangleRenderUnit(Command(Unbatched(Brushes.Red, BoxA, new Pen(Brushes.Black, 2))),
            Ctx((UIBasicEffect)_effect.Clone(), strokeEffect));
        var stroke = unit.StrokeRenderer;
        Assert.That(stroke, Is.InstanceOf<GpuStrokeRenderComponent>(), "solid pen + StrokeEffect -> GPU stroke");

        unit.UpdateWithDrawCommand(Command(Unbatched(Brushes.Red, BoxB, new Pen(Brushes.Black, 2))));
        Assert.That(unit.StrokeRenderer, Is.SameAs(stroke), "same-topology resize updates the GPU stroke in place");
    }

    [Test]
    public void Line_DashOffsetOnlyChange_Repoints_NoRebuild()
    {
        var strokeEffect = new StrokeEffect(_device);
        IDrawCommand LineCmd(double dashOffset, double endX) =>
            Command(new LinePayload(new Vector2<double>(0, 0), new Vector2<double>((float)endX, 50),
                new Pen(Brushes.Black, 3, dashOffset, new double[] { 6, 4 })));

        var unit = new LineRenderUnit(LineCmd(0, 100), Ctx((UIBasicEffect)_effect.Clone(), strokeEffect));
        var stroke = unit.StrokeRenderer;
        Assert.That(stroke, Is.InstanceOf<GpuStrokeRenderComponent>(), "solid dashed line -> GPU stroke");

        // Same endpoints, only the dash offset animates -> repoint, no per-frame buffer rebuild (the reported case).
        unit.UpdateWithDrawCommand(LineCmd(20, 100));
        Assert.That(unit.StrokeRenderer, Is.SameAs(stroke), "dash-offset-only change on a line must repoint, not rebuild");

        // An endpoint move keeps the topology: the dashes are a mask over the ribbon, so the points are rewritten in place.
        unit.UpdateWithDrawCommand(LineCmd(20, 130));
        Assert.That(unit.StrokeRenderer, Is.SameAs(stroke), "a dashed line moved end updates in place, nothing is cut");
    }

    [Test]
    public void ColorOnlyChange_KeepsGeometryRenderer_NoRebuild()
    {
        var unit = NewRectUnit(Rect(Brushes.Red, BoxA, pen: null));
        var geomBefore = unit.GeometryRenderer;

        unit.UpdateWithDrawCommand(Command(Rect(Brushes.Blue, BoxA, pen: null)));
        Assert.That(unit.GeometryRenderer, Is.SameAs(geomBefore), "color-only change must not rebuild the buffer");
    }

    [Test]
    public void HeadlessPresenter_IsMadeOnAnyDevice()
    {
        var parameters = new PresentationParameters(PresenterType.Headless, 256, 256, IntPtr.Zero);
        var presenter = _device.CreatePresenter(parameters, "test_headless");

        TestContext.WriteLine($"Headless presenter = {presenter.GetType().Name}");
        Assert.That(presenter.RenderTarget, Is.Not.Null, "a headless presenter must expose a render target");
        Assert.That(presenter.GetCurrentImage(), Is.Not.Null);

        presenter.Dispose();
    }

    [Test]
    public void OffscreenRenderer_RendersFrame_AndReadsBackAnImage()
    {
        var factory = new RenderUnitFactory(_device, _resourceFactory);
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64);

        TestContext.WriteLine($"Offscreen presenter = {renderer.Presenter.GetType().Name}");

        var root = new TestRoot(64, 64);
        // Two differently-colored rects, separated horizontally and centered vertically (so the sample points
        // are robust to a Y flip). This verifies PER-DRAW isolation: each draw must keep its own color - the
        // exact thing that removing the per-unit effect clone (and the state cache) could break.
        var control = new TestControl
        {
            RenderAction = s => s
                .DrawRectangle(Brushes.Red, new Rect(4, 20, 24, 24))
                .DrawRectangle(Brushes.Green, new Rect(36, 20, 24, 24))
        };
        root.Add(control);

        renderer.ClearColor = Colors.CornflowerBlue;
        Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");

        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"offscreen_{System.Guid.NewGuid():N}.png");
        renderer.Save(path, ImageFileType.Png);
        try
        {
            var img = Adamantium.Imaging.Image.Load(path);
            var px = img.GetPixelBuffer(0, 0);
            var left = px.GetPixel<uint>(16, 32);  // inside the first (red) rect
            var right = px.GetPixel<uint>(48, 32); // inside the second (green) rect
            var bg = px.GetPixel<uint>(2, 2);      // cleared background
            TestContext.WriteLine($"left=0x{left:X8} right=0x{right:X8} bg=0x{bg:X8}");

            Assert.That(bg, Is.Not.EqualTo(0u), "background must be cleared to a visible color");
            Assert.That(left, Is.Not.EqualTo(bg), "first rect must render over the background");
            Assert.That(right, Is.Not.EqualTo(bg), "second rect must render over the background");
            Assert.That(left, Is.Not.EqualTo(right), "the two rects must keep their distinct per-draw colors");
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    // Renderer clipping: a child whose draw OVERFLOWS its ClipToBounds parent must be scissored to the parent's
    // bounds. This is the foundation the ScrollViewer (and ContentControl/Presenter transitions) need - without the
    // per-unit scissor the overflow bleeds across the whole window. Sample points are chosen to read the same way
    // under a vertical flip of the copied image (center row/column, and Y points that are background in either orientation).
    [Test]
    public void ClipToBounds_Parent_ScissorsOverflowingChild()
    {
        var factory = new RenderUnitFactory(_device, _resourceFactory);
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.CornflowerBlue };

        // A 24x24 clipping window at (20,20); inside it a child whose 64x64 red draw overflows it on all sides.
        // Geometry is set directly (Bounds/RenderSize, the inputs WorldTransform + the scissor read) so the test
        // doesn't depend on a layout pass - the window spans x,y 20..44 and the child's red draw shares that origin.
        var child = new TestControl
        {
            RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 64, 64)),
            Bounds = new Rect(0, 0, 64, 64),
            RenderSize = new Size<double>(64, 64)
        };
        var clip = new TestControl
        {
            ClipToBounds = true,
            Bounds = new Rect(20, 20, 24, 24),
            RenderSize = new Size<double>(24, 24)
        };
        clip.Add(child);

        var root = new TestRoot(64, 64);
        root.Add(clip);

        Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");

        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"clip_{System.Guid.NewGuid():N}.png");
        renderer.Save(path, ImageFileType.Png);
        try
        {
            var img = Adamantium.Imaging.Image.Load(path);
            var px = img.GetPixelBuffer(0, 0);
            var inside = px.GetPixel<uint>(32, 32);        // center of the clip window -> red survives
            var clippedRight = px.GetPixel<uint>(54, 32);  // within the red draw (x<64) but right of the window -> clipped
            var clippedV = px.GetPixel<uint>(32, 54);      // outside the window in Y -> clipped (flip-safe: row 9 is above the draw, also bg)
            var bg = px.GetPixel<uint>(2, 2);              // cleared background
            TestContext.WriteLine($"inside=0x{inside:X8} clippedRight=0x{clippedRight:X8} clippedV=0x{clippedV:X8} bg=0x{bg:X8}");

            Assert.That(bg, Is.Not.EqualTo(0u), "background must be a visible clear color");
            Assert.That(inside, Is.Not.EqualTo(bg), "inside the clip window the child must render");
            Assert.That(clippedRight, Is.EqualTo(bg), "child overflow to the right of the window must be scissored away");
            Assert.That(clippedV, Is.EqualTo(bg), "child overflow past the window in Y must be scissored away");
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    // The framework adorner stage: a SelectionAdorner drawn as a SECOND pass on top of the content. Proves the
    // overlay renders over the content (the frame covers the red box's edge, the background stays cleared) -
    // i.e. RenderBounds-driven tooling frames from the framework, not the host. Raw BGRA copied out avoids Image.Load.
    [Test]
    public void Adorner_DrawsSelectionFrame_OnTopOfContent()
    {
        var factory = new RenderUnitFactory(_device, _resourceFactory);
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.Black };

        var box = new Adamantium.UI.Controls.Shapes.Rectangle { Width = 40, Height = 40, Fill = Brushes.Red };
        box.Measure(new Size<double>(64, 64));
        box.Arrange(new Rect(10, 10, 40, 40));

        var root = new TestRoot(64, 64);
        root.Add(box);

        // Selection frame on the box: drawn on top, just inside its bounds, with no corner handles.
        renderer.Adorners = [new Adamantium.UI.Controls.Adorners.SelectionAdorner(box)];

        Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");

        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"adorner_{System.Guid.NewGuid():N}.bgra");
        renderer.SaveRaw(path);
        try
        {
            var bytes = System.IO.File.ReadAllBytes(path);   // native B8G8R8A8, top-left origin (no Y flip)
            bool Black(int x, int y) { var o = (y * 64 + x) * 4; return bytes[o] < 40 && bytes[o + 1] < 40 && bytes[o + 2] < 40; }
            bool Red(int x, int y)   { var o = (y * 64 + x) * 4; return bytes[o] < 100 && bytes[o + 1] < 100 && bytes[o + 2] > 140; }
            bool White(int x, int y) { var o = (y * 64 + x) * 4; return bytes[o] > 180 && bytes[o + 1] > 180 && bytes[o + 2] > 180; }

            Assert.Multiple(() =>
            {
                Assert.That(Red(30, 30), Is.True, "content (red box) must render");
                Assert.That(Black(2, 2), Is.True, "background outside the adorned area stays cleared");
                Assert.That(Red(12, 30), Is.False, "the selection frame renders ON TOP of the box's edge");
                Assert.That(White(15, 15), Is.False, "no corner handle: nothing is dragged by its corners");
            });
        }
        finally { System.IO.File.Delete(path); }
    }

    // The FOCUS RING: unlike the selection frame it paints nothing itself - its whole look is a ControlTemplate (the
    // theme's, or a control's own FocusVisualStyle), so what has to be proven is that a TEMPLATED adorner reaches the
    // screen at all, and lands OUTSIDE the control it rings. Built exactly the way AdornerRenderProcessor builds it:
    // size the adorner to its (outset) bounds, then hand the stage the whole flattened subtree.
    [Test]
    public void Adorner_FocusRing_FromItsTemplate_DrawsOutsideTheControl()
    {
        var factory = new RenderUnitFactory(_device, _resourceFactory);
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.Black };

        var box = new Adamantium.UI.Controls.Shapes.Rectangle { Width = 40, Height = 40, Fill = Brushes.Red };
        box.Measure(new Size<double>(64, 64));
        box.Arrange(new Rect(10, 10, 40, 40));

        var root = new TestRoot(64, 64);
        root.Add(box);

        var ring = new Adamantium.UI.Controls.Adorners.FocusAdorner(box) { Outset = 2 };
        ring.Template = new Adamantium.UI.Core.Templates.ControlTemplate(() =>
            new Adamantium.UI.Core.Templates.TemplateResult
            {
                RootComponent = new Adamantium.UI.Controls.Decorators.Border
                {
                    BorderThickness = new Thickness(2),
                    BorderBrush = Brushes.Lime
                }
            });

        var bounds = ring.AdornedBounds;   // the box's own space, pushed out by the outset
        ((IMeasurableComponent)ring).Measure(bounds.Size, true);
        ((IMeasurableComponent)ring).Arrange(bounds, true);

        var flat = new System.Collections.Generic.List<IUIComponent>();
        void Flatten(IUIComponent c)
        {
            flat.Add(c);
            foreach (var child in c.VisualChildren) Flatten(child);
        }
        Flatten(ring);
        renderer.Adorners = flat;

        Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");

        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"focusring_{System.Guid.NewGuid():N}.bgra");
        renderer.SaveRaw(path);
        try
        {
            var bytes = System.IO.File.ReadAllBytes(path);   // B8G8R8A8, top-left origin
            bool Ring(int x, int y) { var o = (y * 64 + x) * 4; return bytes[o + 1] > 150 && bytes[o] < 110 && bytes[o + 2] < 110; }
            bool Red(int x, int y) { var o = (y * 64 + x) * 4; return bytes[o] < 100 && bytes[o + 1] < 100 && bytes[o + 2] > 140; }

            Assert.Multiple(() =>
            {
                Assert.That(Red(30, 30), Is.True, "sanity: the control itself is still drawn");
                // The box spans 10..50; outset 2 puts the ring's own 2px line at x = 8..9, clear of the control.
                Assert.That(Ring(8, 30) || Ring(9, 30), Is.True, "the ring is drawn, and OUTSIDE the control");
                Assert.That(Ring(30, 8) || Ring(30, 9), Is.True, "...on the top edge too");
            });
        }
        finally { System.IO.File.Delete(path); }
    }

    // An overlay - a popup's content, an adorner - draws its children in the window's paint order: a sheet added after
    // the text on it, lowered by ZIndex, stays under the text instead of covering it.
    [Test]
    public void Overlay_AChildAddedLaterButLowered_IsDrawnUnderItsSiblings()
    {
        var factory = new RenderUnitFactory(_device, _resourceFactory);
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.Black };

        var text = new Adamantium.UI.Controls.Shapes.Rectangle { Width = 20, Height = 20, Fill = Brushes.Red };
        var sheet = new Adamantium.UI.Controls.Shapes.Rectangle { Width = 60, Height = 60, Fill = Brushes.White, ZIndex = -2 };
        var overlay = new Adamantium.UI.Controls.Panels.Grid();
        overlay.Children.Add(text);
        overlay.Children.Add(sheet);
        var root = new TestRoot(64, 64);
        overlay.AttachToRoot(root, ownsLayout: true);   // as a popup's content joins its window
        ((IMeasurableComponent)overlay).Measure(new Size<double>(64, 64), true);
        ((IMeasurableComponent)overlay).Arrange(new Rect(0, 0, 64, 64), true);

        var flat = new List<IUIComponent>();
        RenderCache.FlattenInPaintOrder(overlay, flat);
        renderer.Adorners = flat;

        Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");

        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"overlayorder_{Guid.NewGuid():N}.bgra");
        renderer.SaveRaw(path);
        try
        {
            var bytes = System.IO.File.ReadAllBytes(path);   // B8G8R8A8, top-left origin
            var onText = (10 * 64 + 10) * 4;    // both stand at the top left: the text 20 across, the sheet 60
            var onSheet = (40 * 64 + 40) * 4;
            Assert.Multiple(() =>
            {
                Assert.That(bytes[onText + 2] > 200 && bytes[onText + 1] < 60, Is.True, "the text over its sheet");
                Assert.That(bytes[onSheet + 1] > 200, Is.True, "the sheet around it");
            });
        }
        finally { System.IO.File.Delete(path); }
    }

    private sealed class AdornerViewport : Adamantium.UI.Controls.Decorators.Border
    {
        public override bool ClipsAdorners => true;
    }

    // A ring under a scaling ancestor is drawn scaled, so the viewport must admit its standoff scaled too: admitted in
    // world units as is, a control flush against a zoomed scroll area wore a ring shaved by half.
    [Test]
    public void Adorner_FocusRing_UnderAScale_KeepsItsWholeStandoffAtAViewportEdge()
    {
        var factory = new RenderUnitFactory(_device, _resourceFactory);
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.Black };

        var box = new Adamantium.UI.Controls.Shapes.Rectangle
        {
            Width = 8,
            Height = 8,
            Fill = Brushes.Red,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = new Transform { ScaleX = 2, ScaleY = 2 }
        };
        var viewport = new AdornerViewport { ClipToBounds = true, Child = box };
        viewport.Measure(new Size<double>(32, 32));
        viewport.Arrange(new Rect(16, 16, 32, 32));

        var root = new TestRoot(64, 64);
        root.Add(viewport);

        var ring = new Adamantium.UI.Controls.Adorners.FocusAdorner(box) { Outset = 2 };
        ring.Template = new Adamantium.UI.Core.Templates.ControlTemplate(() =>
            new Adamantium.UI.Core.Templates.TemplateResult
            {
                RootComponent = new Adamantium.UI.Controls.Decorators.Border
                {
                    BorderThickness = new Thickness(2),
                    BorderBrush = Brushes.Lime
                }
            });

        var bounds = ring.AdornedBounds;
        ((IMeasurableComponent)ring).Measure(bounds.Size, true);
        ((IMeasurableComponent)ring).Arrange(bounds, true);

        var flat = new System.Collections.Generic.List<IUIComponent>();
        void Flatten(IUIComponent c)
        {
            flat.Add(c);
            foreach (var child in c.VisualChildren)
            {
                Flatten(child);
            }
        }

        Flatten(ring);
        renderer.Adorners = flat;

        Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");

        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"scaledring_{System.Guid.NewGuid():N}.bgra");
        renderer.SaveRaw(path);
        try
        {
            var bytes = System.IO.File.ReadAllBytes(path);
            bool Ring(int x, int y)
            {
                var o = (y * 64 + x) * 4;
                return bytes[o + 1] > 150 && bytes[o] < 110 && bytes[o + 2] < 110;
            }

            Assert.Multiple(() =>
            {
                // The box is 16..32 on screen; outset 2 and line 2, both doubled, put the ring at 12..16.
                Assert.That(Ring(14, 24), Is.True, "sanity: the inner half of the ring is drawn");
                Assert.That(Ring(12, 24), Is.True, "the outer half of the ring was cut by the viewport");
                Assert.That(Ring(24, 12), Is.True, "...on the top edge too");
            });
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    // An element that FILLS the surface (touches every edge): the selection chrome must be drawn INSIDE its bounds so it
    // stays within the window framebuffer. Regression: it used to inflate the frame + handles OUTSIDE the bounds, so for
    // an edge element they fell off-window and were clipped to a few corner specks (the designer's "no frame" bug).
    [Test]
    public void Adorner_OnEdgeTouchingElement_StaysInsideBounds_NotClipped()
    {
        var factory = new RenderUnitFactory(_device, _resourceFactory);
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.Black };

        var box = new Adamantium.UI.Controls.Shapes.Rectangle { Width = 64, Height = 64, Fill = Brushes.Red };
        box.Measure(new Size<double>(64, 64));
        box.Arrange(new Rect(0, 0, 64, 64));   // fills the surface -> touches every edge

        var root = new TestRoot(64, 64);
        root.Add(box);
        renderer.Adorners = [new Adamantium.UI.Controls.Adorners.SelectionAdorner(box)];
        Assert.That(renderer.RenderFrame(root), Is.True);

        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"adorner_edge_{System.Guid.NewGuid():N}.bgra");
        renderer.SaveRaw(path);
        try
        {
            var bytes = System.IO.File.ReadAllBytes(path);   // B8G8R8A8, top-left origin
            // CornflowerBlue ~ (R100,G149,B237): high B, LOW R - distinct from white (high R) and red (low B).
            bool Frame(int x, int y) { var o = (y * 64 + x) * 4; return bytes[o] > 150 && bytes[o + 2] < 160 && bytes[o + 1] > 90; }
            bool White(int x, int y) { var o = (y * 64 + x) * 4; return bytes[o] > 180 && bytes[o + 1] > 180 && bytes[o + 2] > 180; }
            bool Red(int x, int y)   { var o = (y * 64 + x) * 4; return bytes[o] < 100 && bytes[o + 1] < 100 && bytes[o + 2] > 140; }

            bool AnyFrameInLeftStrip() { for (var x = 0; x < 6; x++) for (var y = 26; y < 38; y++) if (Frame(x, y)) return true; return false; }
            bool AnyWhiteInTopLeft()   { for (var x = 0; x < 10; x++) for (var y = 0; y < 10; y++) if (White(x, y)) return true; return false; }

            Assert.Multiple(() =>
            {
                Assert.That(AnyFrameInLeftStrip(), Is.True, "frame is drawn INSIDE the left edge, not clipped off-window");
                Assert.That(AnyWhiteInTopLeft(), Is.False, "no corner handle in the top-left corner");
                Assert.That(Red(32, 32), Is.True, "the element still shows through the center");
            });
        }
        finally { System.IO.File.Delete(path); }
    }

    // Multi-state oracle for the dynamic-state cache: two draws with DIFFERENT blend equations must each honor
    // their own blend. White @ 50% over black -> AlphaBlend gives gray, Premultiplied gives white. If the
    // state cache wrongly drops the blend change for the second draw, both come out identical.
    [Test]
    public void StateCache_PerDrawBlendChange_IsHonored()
    {
        var prms = new PresentationParameters(PresenterType.RenderTarget, 64, 64, IntPtr.Zero);
        using var presenter = _device.CreatePresenter(prms, "blend_test");

        // Unbatched: the blend equation lives on the unit's OWN GeometryRenderer, which a batched rect does not have.
        // ONE effect for both, as a render unit factory shares it: the pass stays bound and only the blend changes.
        var effect = (UIBasicEffect)_effect.Clone();
        var left = new RectangleRenderUnit(Command(Unbatched(Brushes.White, new Rect(4, 20, 24, 24), null), 0.5f),
            Ctx(effect));
        left.GeometryRenderer.ColorBlendEquation = ColorBlendEquations.AlphaBlend;
        var right = new RectangleRenderUnit(Command(Unbatched(Brushes.White, new Rect(36, 20, 24, 24), null), 0.5f),
            Ctx(effect));
        right.GeometryRenderer.ColorBlendEquation = ColorBlendEquations.Premultiplied;

        var proj = Matrix4x4.CreateOrthoOffCenter<float>(0, 64, 0, 64, 0, 100000);
        left.Update(Matrix4x4F.Identity, proj, 1.0);
        right.Update(Matrix4x4F.Identity, proj, 1.0);

        var vp = new Viewport<float>(0, 0, 64, 64, 0, 1);
        var sc = new Rectangle<int>(0, 0, 64, 64);

        _device.ClearColor = Colors.Black;
        _device.SetRenderTargets(presenter.RenderTarget);
        _device.SetDepthBuffer(presenter.DepthBuffer);
        _device.MSAALevel = presenter.MSAALevel;
        _device.Presenter = presenter;
        Assert.That(_device.BeginDraw(), Is.True);
        _device.SetViewports(vp);
        _device.SetScissors(sc);
        left.Render();
        right.Render();
        _device.EndDraw();
        _device.Submit();
        presenter.Present();
        _device.FrameEnded();
        _device.DeviceWaitIdle();

        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"blend_{System.Guid.NewGuid():N}.png");
        presenter.RenderTarget.Save(path, ImageFileType.Png);
        try
        {
            var img = Adamantium.Imaging.Image.Load(path);
            var px = img.GetPixelBuffer(0, 0);
            var alpha = px.GetPixel<uint>(16, 32);  // AlphaBlend -> gray
            var premul = px.GetPixel<uint>(48, 32); // Premultiplied -> white
            var bg = px.GetPixel<uint>(2, 2);       // black
            TestContext.WriteLine($"alphaBlend=0x{alpha:X8} premultiplied=0x{premul:X8} bg=0x{bg:X8}");

            Assert.That(alpha, Is.Not.EqualTo(bg), "alpha-blended rect must render");
            Assert.That(premul, Is.Not.EqualTo(bg), "premultiplied rect must render");
            Assert.That(alpha, Is.Not.EqualTo(premul), "different blend states must produce different results");
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    // Leak regression: every GraphicsResource used to be rooted in the device's resource set for its whole
    // lifetime (no removal on Dispose) - a steady memory leak as buffers/RTs churned. Disposing must now
    // unregister them.
    [Test]
    public void GraphicsResources_Unregister_OnDispose()
    {
        int before = _device.RegisteredResourceCount;

        var verts = new Adamantium.Graphics.Core.Vertices.UIVertex[3];
        var buffers = new System.Collections.Generic.List<Adamantium.Graphics.Buffer>();
        for (int i = 0; i < 50; i++)
            buffers.Add(Adamantium.Graphics.Buffer.Vertex.New(_device, verts));

        Assert.That(_device.RegisteredResourceCount, Is.EqualTo(before + 50), "resources must register on creation");

        foreach (var b in buffers) b.Dispose();

        Assert.That(_device.RegisteredResourceCount, Is.EqualTo(before), "disposed resources must unregister (no leak)");
    }

    // Leak regression: disposing a unit must dispose its renderers (geometry + stroke). Previously the unit
    // dropped them, leaking their vertex/index buffers on every cache replace and window resize.
    [Test]
    public void RenderUnit_Dispose_FreesItsRenderers()
    {
        var prms = new PresentationParameters(PresenterType.RenderTarget, 64, 64, IntPtr.Zero);
        using var presenter = _device.CreatePresenter(prms, "dispose_test");
        var effect = (UIBasicEffect)_effect.Clone();
        var before = _device.RegisteredResourceCount;   // taken AFTER the presenter and the effect, so only the unit's resources count

        // Unbatched: only a unit that owns renderers has buffers to leak (a batched rect allocates none by design).
        var unit = new RectangleRenderUnit(
            Command(Unbatched(Brushes.Red, new Rect(0, 0, 32, 32), new Pen(Brushes.Black, 2))),
            Ctx(effect));

        // The renderers allocate their GPU buffers LAZILY, on the first INDIVIDUAL draw (UIRenderComponent.Render rents
        // its ring slot there), so constructing the unit allocates nothing - it must actually be drawn once before there
        // is anything to leak.
        DrawOnce(presenter, unit);
        Assert.That(_device.RegisteredResourceCount, Is.GreaterThan(before), "drawing the unit allocates its geometry + stroke buffers");

        unit.Dispose();
        Assert.That(_device.RegisteredResourceCount, Is.EqualTo(before),
            "disposing a unit must dispose its renderers' buffers (they leaked on every rebuild/resize)");
    }

    // One full individual draw of a single unit into an off-screen presenter (the shortest path that forces the lazy
    // per-unit buffer allocation).
    private void DrawOnce(GraphicsPresenter presenter, IRenderUnit unit)
    {
        var proj = Matrix4x4.CreateOrthoOffCenter<float>(0, 64, 0, 64, 0, 100000);
        unit.Update(Matrix4x4F.Identity, proj, 1.0);

        _device.ClearColor = Colors.Black;
        _device.SetRenderTargets(presenter.RenderTarget);
        _device.SetDepthBuffer(presenter.DepthBuffer);
        _device.MSAALevel = presenter.MSAALevel;
        _device.Presenter = presenter;
        Assert.That(_device.BeginDraw(), Is.True);
        _device.SetViewports(new Viewport<float>(0, 0, 64, 64, 0, 1));
        _device.SetScissors(new Rectangle<int>(0, 0, 64, 64));
        unit.PreRender();
        unit.Render();
        _device.EndDraw();
        _device.Submit();
        presenter.Present();
        _device.FrameEnded();
        _device.DeviceWaitIdle();
    }

    // Leak regression: an MSAA RenderTarget owns a resolve texture (a ToDispose'd child). Texture.Dispose did
    // not call base, so the resolve texture leaked on every window resize.
    [Test]
    public void RenderTarget_Dispose_FreesResolveTexture()
    {
        var before = _device.RegisteredResourceCount;

        var rt = _device.CreateRenderTarget(64, 64, MSAALevel.X4, SurfaceFormat.R8G8B8A8.UNorm);
        Assert.That(_device.RegisteredResourceCount, Is.GreaterThan(before), "RT + its resolve texture register");

        rt.Dispose();
        Assert.That(_device.RegisteredResourceCount, Is.EqualTo(before),
            "disposing a RenderTarget must also free its resolve texture (it leaked on every resize)");
    }

    private static uint[] Drawn(OffscreenTestRenderer renderer, TestRoot root, int width, int height)
    {
        Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"paletted_{Guid.NewGuid():N}.png");
        renderer.Save(path, ImageFileType.Png);
        try
        {
            var pixels = Adamantium.Imaging.Image.Load(path).GetPixelBuffer(0, 0);
            var result = new uint[width * height];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    result[y * width + x] = pixels.GetPixel<uint>(x, y);
                }
            }

            return result;
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    private static int ChannelDifference(uint a, uint b)
    {
        var worst = 0;
        for (var shift = 0; shift < 32; shift += 8)
        {
            worst = Math.Max(worst, Math.Abs((int)((a >> shift) & 0xFF) - (int)((b >> shift) & 0xFF)));
        }

        return worst;
    }

    // A paletted frame array stores one byte per pixel and looks the color up in the shader; scaled, it must give the
    // very pixels the full-color frame gives, filtering included.
    [Test]
    public void APalettedAnimationDrawsTheSamePixelsAsItsFullColorFrame()
    {
        const int width = 320;
        const int height = 160;
        var resources = new DeviceResourceFactory(_device);
        using var renderer = new OffscreenTestRenderer(_device, new RenderUnitFactory(_device, resources), width, height)
        {
            ClearColor = Colors.Black
        };

        using var picture = Animation();
        var destination = new Rect(3, 5, 311, 147);

        var fullColorRoot = new TestRoot(width, height);
        fullColorRoot.Add(new TestControl { RenderAction = s => s.DrawImage(picture, null, destination, new CornerRadius(0)) });
        var fullColor = Drawn(renderer, fullColorRoot, width, height);

        BuildFrameArray(picture, resources);

        Assume.That(picture.FramePalette, Is.Not.Null, "precondition: the animation fits one palette");

        var palettedRoot = new TestRoot(width, height);
        palettedRoot.Add(new TestControl { RenderAction = s => s.DrawImageFrame(picture, null, destination, new CornerRadius(0), 0) });
        var paletted = Drawn(renderer, palettedRoot, width, height);

        var worst = 0;
        for (var i = 0; i < fullColor.Length; i++)
        {
            worst = Math.Max(worst, ChannelDifference(fullColor[i], paletted[i]));
        }

        Assert.That(fullColor.Distinct().Count(), Is.GreaterThan(100), "precondition: the picture was actually drawn");
        Assert.That(worst, Is.LessThanOrEqualTo(2), "the paletted frame differs from the full-color one");
    }

    // The card was opened again and what lived on it died: the frames are decoded and uploaded once more.
    [Test]
    public void AnAnimationWhoseTexturesDiedWithTheirDevice_IsBuiltAgain()
    {
        const int side = 64;
        var resources = new DeviceResourceFactory(_device);
        using var picture = Animation();
        BuildFrameArray(picture, resources);
        var (array, palette) = (picture.FrameArrayTexture, picture.FramePalette);
        Assume.That(palette, Is.Not.Null, "precondition: the animation fits one palette");
        var before = DrawnFrame();
        GpuTestDevice.Reclaim();
        array.Dispose();
        palette.Dispose();

        BuildFrameArray(picture, resources);

        Assert.That(picture.FrameArrayTexture, Is.Not.Null.And.Not.SameAs(array));
        Assert.That(picture.FramePalette, Is.Not.Null.And.Not.SameAs(palette));
        Assert.That(before.Distinct().Count(), Is.GreaterThan(100), "precondition: the picture was actually drawn");
        Assert.That(DrawnFrame(), Is.EqualTo(before));

        uint[] DrawnFrame()
        {
            using var renderer = new OffscreenTestRenderer(_device, new RenderUnitFactory(_device, resources), side, side)
            {
                ClearColor = Colors.Black
            };
            var root = new TestRoot(side, side);
            root.Add(new TestControl
            {
                RenderAction = s => s.DrawImageFrame(picture, null, new Rect(0, 0, side, side), new CornerRadius(0), 0)
            });
            return Drawn(renderer, root, side, side);
        }
    }

    // Freed on the finalizer thread, the textures left the registry under another test and could die under a frame.
    [Test]
    public void AnAnimationNobodyDisposed_RetiresItsTextures_FromTheFinalizerToo()
    {
        var (picture, array, palette) = TexturesOfAnAnimationLeftToTheCollector(new DeviceResourceFactory(_device));
        Assume.That(palette, Is.Not.Null, "precondition: the animation fits one palette");

        // The frame array's build task may still hold the picture for a moment after the texture is set.
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (picture.IsAlive && waited.Elapsed < TimeSpan.FromSeconds(10))
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.That(picture.IsAlive, Is.False, "a picture nobody holds is collected");
        Assert.Multiple(() =>
        {
            Assert.That(array.IsDisposed, Is.False, "the frame array is retired, not destroyed");
            Assert.That(palette.IsDisposed, Is.False, "the palette is retired, not destroyed");
        });

        GpuTestDevice.Reclaim();

        Assert.Multiple(() =>
        {
            Assert.That(array.IsDisposed, Is.True, "a retired frame array is freed when the device reclaims");
            Assert.That(palette.IsDisposed, Is.True, "a retired palette is freed when the device reclaims");
        });
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (WeakReference Picture, ITexture Array, ITexture Palette) TexturesOfAnAnimationLeftToTheCollector(
        IResourceFactory resources)
    {
        var picture = Animation();
        BuildFrameArray(picture, resources);
        return (new WeakReference(picture), picture.FrameArrayTexture, picture.FramePalette);
    }

    private static Adamantium.UI.Core.Media.Imaging.BitmapImage Animation()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (!System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "Adamantium.UI.Sandbox.Content", "Textures", "RotatingEarth2.gif")))
        {
            dir = dir.Parent;
        }

        return new Adamantium.UI.Core.Media.Imaging.BitmapImage(
            BitmapLoader.Load(System.IO.Path.Combine(dir.FullName, "Adamantium.UI.Sandbox.Content", "Textures", "RotatingEarth2.gif")));
    }

    private static void BuildFrameArray(Adamantium.UI.Core.Media.Imaging.BitmapImage picture, IResourceFactory resources)
    {
        picture.RequestFrameArrayTexture(resources);
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (picture.FrameArrayTexture == null && waited.Elapsed < TimeSpan.FromSeconds(30))
        {
            System.Threading.Thread.Sleep(20);
        }
    }

    private sealed class StubResourceFactory : IResourceFactory
    {
        public uint MaxTextureDimension => uint.MaxValue;
        public uint MaxTextureArrayLayers => uint.MaxValue;

        public ITexture CreateTexture(TextureDescription description, byte[] pixelData) => throw new NotSupportedException();
        public ITexture CreateTextureArray(TextureDescription description, System.Collections.Generic.IReadOnlyList<byte[]> layers) => throw new NotSupportedException();
        public ITexture ImportSharedSurface(SharedSurfaceDescriptor descriptor) => throw new NotSupportedException();
        public IRenderTarget CreateRenderTarget(uint width, uint height, MSAALevel msaa, SurfaceFormat format, TextureLayout desiredLayout) => throw new NotSupportedException();
        public FontRenderer GetFontRenderer(IGraphicsDevice graphicsDevice) => throw new NotSupportedException();
    }
}
