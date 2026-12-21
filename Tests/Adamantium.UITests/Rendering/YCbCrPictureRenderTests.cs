using System;
using System.Runtime.InteropServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Vulkan;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Rendering;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

/// <summary>
/// A shared surface of Y'CbCr in planes (NV12) is drawn as the picture it holds: sampled as RGB through its conversion,
/// frame after frame as the producer writes it. A brush, which has no sampler of that conversion, draws nothing with it.
/// </summary>
[TestFixture]
[Category("Gpu")]
public class YCbCrPictureRenderTests
{
    private const uint Size = 16;
    private const uint Dim = 64;

    private static readonly YCbCrConversion Bt709 =
        new(TexelFormat.G8_B8R8_2PLANE_420_UNORM, YCbCrMatrix.Bt709, YCbCrRange.Limited);

    private IGraphicsDevice _device;
    private DeviceResourceFactory _factory;
    private SharedSurface _surface;

    [SetUp]
    public void Produce()
    {
        _device = GpuTestDevice.Device;
        if (!_device.Adapter.SupportsYCbCrConversion)
        {
            Assert.Ignore("The GPU turns no Y'CbCr texture to RGB.");
        }

        _factory = new DeviceResourceFactory(_device);
        _surface = SharedSurface.CreateInDevice(_device, Size, Size, Bt709);
    }

    [TearDown]
    public void Free()
    {
        GpuTestDevice.Reclaim();
        _surface?.Dispose();
    }

    // The whole first frame red; the next one's left half green, its right half as it was.
    [Test]
    public void ASurfaceOfPlanes_IsDrawnAsItsColors_FrameAfterFrame()
    {
        using var image = new SharedSurfaceImage(_surface.Descriptor);
        using var renderer = new OffscreenTestRenderer(_device, new RenderUnitFactory(_device, _factory), Dim, Dim)
        {
            ClearColor = Colors.Black
        };
        var root = new TestRoot(Dim, Dim);
        root.Add(new TestControl
        {
            RenderAction = s => s.DrawImage(image, null, new Rect(0, 0, Dim, Dim), new CornerRadius(0))
        });

        Write(Red(0, Size), 1);
        Assert.That(renderer.RenderFrame(root), Is.True);
        var first = PixelAt(renderer, Dim / 2, Dim / 2);

        Write(Green(0, Size / 2), 2);
        Assert.That(renderer.RenderAgain(root), Is.True);
        var left = PixelAt(renderer, Dim / 4, Dim / 2);
        var right = PixelAt(renderer, Dim * 3 / 4, Dim / 2);

        Assert.Multiple(() =>
        {
            AssertColor(first, 255, 0, 0, "the first frame");
            AssertColor(left, 0, 255, 0, "the region the next frame wrote");
            AssertColor(right, 255, 0, 0, "the rest of it, as it was");
            Assert.That(first[3], Is.EqualTo(255), "the picture is opaque");
        });
    }

    [Test]
    public void ABrushOfIt_HasNoTextureToDraw()
    {
        using var image = new SharedSurfaceImage(_surface.Descriptor);

        Assert.That(TextureBatchCollector.BrushTexture(new ImageBrush { Source = image }, _factory), Is.Null);
    }

    private void Write(TextureRegionUpdate region, ulong frame)
    {
        Assert.That(_surface.WriteRegions(_device, [region], frame), Is.True);
        _device.DeviceWaitIdle();
    }

    // Red and green of BT.709 in television's range: Y' of every pixel, then CbCr of each 2 by 2.
    private static TextureRegionUpdate Red(int x, uint width) => Solid(x, width, 63, 102, 240);

    private static TextureRegionUpdate Green(int x, uint width) => Solid(x, width, 173, 42, 26);

    private static TextureRegionUpdate Solid(int x, uint width, byte y, byte cb, byte cr)
    {
        var luma = (int)(width * Size);
        var pixels = new byte[luma * 3 / 2];
        pixels.AsSpan(0, luma).Fill(y);
        for (var i = luma; i < pixels.Length; i += 2)
        {
            pixels[i] = cb;
            pixels[i + 1] = cr;
        }

        return new TextureRegionUpdate(0, 0, x, 0, width, Size, pixels);
    }

    // BGRA.
    private static byte[] PixelAt(OffscreenTestRenderer renderer, uint x, uint y)
    {
        using var image = renderer.RenderTarget.ResolveTexture.ToImage();
        var pixel = new byte[4];
        Marshal.Copy(image.DataPointer + (int)((y * Dim + x) * 4), pixel, 0, 4);
        return pixel;
    }

    private static void AssertColor(byte[] bgra, int r, int g, int b, string what) =>
        Assert.That(new int[] { bgra[2], bgra[1], bgra[0] }, Is.EqualTo(new[] { r, g, b }).Within(8), what);
}
