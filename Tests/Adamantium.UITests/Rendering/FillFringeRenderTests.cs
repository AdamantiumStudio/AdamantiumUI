using System;
using System.Runtime.InteropServices;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Rendering;
using Adamantium.UI.Rendering.Retained;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

/// <summary>
/// Pixel-level proof that a fill drawn from its curves covers exactly its own area whatever its brush, and that the mesh
/// path's analytic-AA fringe - still there with curves switched off - lands OUTSIDE the shape and is exactly one DEVICE
/// pixel wide at any scale. Neither is visible from CPU state.
/// </summary>
[TestFixture]
[Category("Gpu")]
public class FillFringeRenderTests
{
    private const int Dim = 240;

    // A square drawn as a GEOMETRY (not a RectanglePayload): the SDF rect batch is self-anti-aliasing and would never
    // build a fringe, so the fringe path needs an arbitrary-geometry fill.
    private static byte[] RenderSquare(double scale, Brush fill = null) =>
        RenderFilled(new RectangleGeometry(new Rect(10, 10, 40, 40)), scale, fill);

    private static byte[] RenderFilled(Geometry geometry, double scale = 1.0, Brush fill = null)
    {
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(device, factory, Dim, Dim) { ClearColor = Colors.Transparent };

        var brush = fill ?? Brushes.Red;
        var content = new TestControl
        {
            RenderAction = s => s.DrawGeometry(brush, geometry)
        };
        content.Bounds = new Rect(0, 0, Dim, Dim);
        content.RenderSize = new Size<double>(Dim, Dim);
        if (scale != 1.0) content.RenderTransform = new Transform { ScaleX = scale, ScaleY = scale };

        var root = new VisualRoot(content, Dim, Dim);
        Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");

        using var img = renderer.RenderTarget.ResolveTexture.ToImage();
        var bytes = new byte[(int)img.TotalSizeInBytes];
        Marshal.Copy(img.DataPointer, bytes, 0, bytes.Length);
        return bytes;
    }

    // B8G8R8A8 copied out of a TRANSPARENT clear, so alpha alone is the coverage at that pixel whatever the fill is.
    private static int Alpha(byte[] pixels, int x, int y) => pixels[(y * Dim + x) * 4 + 3];

    private static void AssertOnePixelEdge(byte[] pixels, int edge)
    {
        var y = edge / 2;   // a row well inside the square's vertical span at either scale

        // The body is opaque right up to its own edge - the fringe must not eat into it.
        Assert.That(Alpha(pixels, edge - 1, y), Is.EqualTo(255), "the last body pixel must stay fully covered");
        // The pixel the contour passes through carries partial coverage: that IS the analytic edge.
        Assert.That(Alpha(pixels, edge, y), Is.InRange(1, 254), "the edge pixel must be partially covered (the fringe)");
        // One device pixel wide - at 4x too, which is the whole point of expanding in screen space.
        Assert.That(Alpha(pixels, edge + 1, y), Is.EqualTo(0), "the fringe must not reach a second pixel");
    }

    // A bar at zero: nothing to fill, and no line where its edge would be.
    [TestCase(0, 40)]
    [TestCase(40, 0)]
    public void AFillOfNoArea_PaintsNothing(double width, double height)
    {
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(device, factory, Dim, Dim) { ClearColor = Colors.Transparent };
        var content = new TestControl
        {
            RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(10, 10, width, height),
                new Adamantium.ProceduralGeometry.CornerRadius(3))
                .DrawRectangle(Brushes.Red, new Rect(100, 100, 40, 40)),
            Bounds = new Rect(0, 0, Dim, Dim), RenderSize = new Size<double>(Dim, Dim),
        };
        Assert.That(renderer.RenderFrame(new VisualRoot(content, Dim, Dim)), Is.True, "off-screen frame must render");

        using var img = renderer.RenderTarget.ResolveTexture.ToImage();
        var pixels = new byte[(int)img.TotalSizeInBytes];
        Marshal.Copy(img.DataPointer, pixels, 0, pixels.Length);
        var painted = 0;
        for (var y = 0; y < 60; y++)
        {
            for (var x = 0; x < 60; x++)
            {
                painted += Alpha(pixels, x, y) > 0 ? 1 : 0;
            }
        }

        Assert.Multiple(() =>
        {
            Assert.That(painted, Is.Zero);
            Assert.That(Alpha(pixels, 120, 120), Is.EqualTo(255), "the one with an area is drawn");
        });
    }

    private static Brush BrushNamed(string name) => name switch
    {
        "Pattern" => new PatternBrush
        {
            Pattern = PatternType.Checkerboard,
            Color1 = Colors.Red,
            Color2 = Colors.Blue,
            CellSize = 8
        },
        "Gradient" => new LinearGradientBrush
        {
            GradientStops = { new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1) }
        },
        // The lit surfaces: no capture behind them, so they draw off-screen as they do in a window.
        "Velvet" => new MaterialBrush { Material = MaterialType.Velvet },
        "Metal" => new MaterialBrush { Material = MaterialType.Metal },
        "Wood" => new MaterialBrush { Material = MaterialType.Wood },
        _ => Brushes.Red
    };

    // Drawn from its curves, a pixel is covered by exactly the share of it inside the shape - no ring feathered past the
    // contour. The right edge falls in the middle of a device pixel at either scale.
    [TestCase("Solid", 1.0, 40.5, 50)]
    [TestCase("Solid", 4.0, 40.125, 200)]
    [TestCase("Pattern", 1.0, 40.5, 50)]
    [TestCase("Pattern", 4.0, 40.125, 200)]
    [TestCase("Gradient", 1.0, 40.5, 50)]
    [TestCase("Gradient", 4.0, 40.125, 200)]
    [TestCase("Velvet", 1.0, 40.5, 50)]
    [TestCase("Metal", 4.0, 40.125, 200)]
    [TestCase("Wood", 1.0, 40.5, 50)]
    public void CurveFill_CoversThePixelItsEdgeHalves_ByHalf(string brush, double scale, double width, int edge)
    {
        var pixels = RenderFilled(new RectangleGeometry(new Rect(10, 10, width, 40)), scale, BrushNamed(brush));
        var y = edge / 2;

        Assert.Multiple(() =>
        {
            Assert.That(Alpha(pixels, edge - 1, y), Is.EqualTo(255), "the last pixel inside stays fully covered");
            Assert.That(Alpha(pixels, edge, y), Is.InRange(120, 135), "the pixel the edge halves is half covered");
            Assert.That(Alpha(pixels, edge + 1, y), Is.EqualTo(0), "nothing past the contour");
        });
    }

    // On a pixel boundary the edge is crisp: the last pixel inside is whole, the first outside untouched.
    [TestCase("Solid", 1.0, 50)]
    [TestCase("Solid", 4.0, 200)]
    [TestCase("Pattern", 1.0, 50)]
    [TestCase("Pattern", 4.0, 200)]
    [TestCase("Gradient", 1.0, 50)]
    [TestCase("Gradient", 4.0, 200)]
    [TestCase("Velvet", 4.0, 200)]
    [TestCase("Metal", 1.0, 50)]
    [TestCase("Wood", 4.0, 200)]
    public void CurveFill_OnAPixelBoundary_IsCrisp(string brush, double scale, int edge)
    {
        var pixels = RenderSquare(scale, BrushNamed(brush));
        var y = edge / 2;

        Assert.Multiple(() =>
        {
            Assert.That(Alpha(pixels, edge - 1, y), Is.EqualTo(255));
            Assert.That(Alpha(pixels, edge, y), Is.EqualTo(0));
        });
    }

    // A geometry of lines has no area: filling it draws nothing, not an edge round an empty body.
    [Test]
    public void FilledLines_DrawNoEdge()
    {
        var rings = new PolylineGeometry([], [[new Vector2<double>(10, 10), new(50, 10), new(50, 50)]]);

        var pixels = RenderFilled(rings);

        var drawn = 0;
        for (var i = 3; i < pixels.Length; i += 4) if (pixels[i] != 0) drawn++;
        Assert.That(drawn, Is.Zero);
    }

    // With curves switched off a fill is its mesh, feathered by the instanced ring expanded in screen pixels: a sign slip
    // there would feather INWARD and a scale leaking into the ring would widen it under a zoom.
    [TestCase("Solid", 1.0, 50)]
    [TestCase("Solid", 4.0, 200)]
    [TestCase("Pattern", 1.0, 50)]
    [TestCase("Pattern", 4.0, 200)]
    [TestCase("Gradient", 1.0, 50)]
    [TestCase("Gradient", 4.0, 200)]
    public void MeshFringe_IsOutside_AndOnePixelWide(string brush, double scale, int edge)
    {
        var curves = InstancedFillCollector.CurvesEnabled;
        InstancedFillCollector.CurvesEnabled = false;
        try
        {
            AssertOnePixelEdge(RenderSquare(scale, BrushNamed(brush)), edge);
        }
        finally
        {
            InstancedFillCollector.CurvesEnabled = curves;
        }
    }

    // A gradient fill on ARBITRARY geometry goes through the instanced gradient pass, whose record now stores the
    // transform RELATIVE to a transform-table slot instead of a baked world. Getting that wrong moves the shape (the
    // classic symptom: it collapses toward the clip origin), so this pins where it lands and that the ramp survives.
    [Test]
    public void InstancedGradientGeometry_LandsWhereItIsPlaced()
    {
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(device, factory, Dim, Dim) { ClearColor = Colors.Transparent };

        var brush = new LinearGradientBrush
        {
            StartPoint = new Vector2<double>(0, 0),
            EndPoint = new Vector2<double>(1, 0),
            GradientStops = { new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1) }
        };
        var content = new TestControl
        {
            RenderAction = s => s.DrawGeometry(brush, new RectangleGeometry(new Rect(10, 10, 40, 40)))
        };
        content.Bounds = new Rect(0, 0, Dim, Dim);
        content.RenderSize = new Size<double>(Dim, Dim);

        var root = new VisualRoot(content, Dim, Dim);
        Assert.That(renderer.RenderFrame(root), Is.True);

        using var img = renderer.RenderTarget.ResolveTexture.ToImage();
        var pixels = new byte[(int)img.TotalSizeInBytes];
        Marshal.Copy(img.DataPointer, pixels, 0, pixels.Length);
        int A(int x, int y) => pixels[(y * Dim + x) * 4 + 3];
        int R(int x, int y) => pixels[(y * Dim + x) * 4 + 2];
        int B(int x, int y) => pixels[(y * Dim + x) * 4 + 0];

        // Inside the square is opaque, outside is empty - i.e. it is drawn at 10..50, not somewhere else.
        Assert.That(A(30, 30), Is.EqualTo(255), "the shape must cover its own bounds");
        Assert.That(A(5, 30), Is.EqualTo(0), "nothing must be drawn left of the shape");
        Assert.That(A(60, 30), Is.EqualTo(0), "nothing must be drawn right of the shape");
        // ...and it is still a left-to-right red->blue ramp.
        Assert.That(R(13, 30), Is.GreaterThan(R(47, 30)), "red must fade out from left to right");
        Assert.That(B(47, 30), Is.GreaterThan(B(13, 30)), "blue must build up towards the right");
    }

    // Same for the PATTERN pass (noise shares this record), which also moved from a baked world onto a slot.
    [Test]
    public void InstancedPatternGeometry_LandsWhereItIsPlaced()
    {
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(device, factory, Dim, Dim) { ClearColor = Colors.Transparent };

        var brush = new PatternBrush
        {
            Pattern = PatternType.Checkerboard,
            Color1 = Colors.Red,
            Color2 = Colors.Blue,
            CellSize = 8
        };
        var content = new TestControl
        {
            RenderAction = s => s.DrawGeometry(brush, new RectangleGeometry(new Rect(10, 10, 40, 40)))
        };
        content.Bounds = new Rect(0, 0, Dim, Dim);
        content.RenderSize = new Size<double>(Dim, Dim);

        var root = new VisualRoot(content, Dim, Dim);
        Assert.That(renderer.RenderFrame(root), Is.True);

        using var img = renderer.RenderTarget.ResolveTexture.ToImage();
        var pixels = new byte[(int)img.TotalSizeInBytes];
        Marshal.Copy(img.DataPointer, pixels, 0, pixels.Length);
        int A(int x, int y) => pixels[(y * Dim + x) * 4 + 3];

        Assert.That(A(30, 30), Is.EqualTo(255), "the shape must cover its own bounds");
        Assert.That(A(5, 30), Is.EqualTo(0), "nothing must be drawn left of the shape");
        Assert.That(A(60, 30), Is.EqualTo(0), "nothing must be drawn right of the shape");

        // Both checker colors must appear inside it - i.e. the pattern is still a pattern, not one flat fill.
        var reds = 0;
        var blues = 0;
        for (var x = 12; x < 48; x++)
        {
            var r = pixels[(30 * Dim + x) * 4 + 2];
            var b = pixels[(30 * Dim + x) * 4 + 0];
            if (r > 200 && b < 60) reds++;
            if (b > 200 && r < 60) blues++;
        }
        Assert.That(reds, Is.GreaterThan(0), "the pattern's first color must show");
        Assert.That(blues, Is.GreaterThan(0), "the pattern's second color must show");
    }

    // The unit factory needs one, but nothing here draws a texture or text.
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
