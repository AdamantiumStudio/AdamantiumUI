using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.TypeParsers;
using Adamantium.UI.Rendering;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

// Two shapes of one form share a mesh and are drawn as instances of it - but each where it stands among the rest: a
// shape drawn over something must not be drawn under it because one of its form was drawn earlier. The arrow of the
// frame chosen in a call stack, a few lines above the stop, took the stop's arrow under the breakpoint it stood on.
[TestFixture]
[Category("Gpu")]
public class InstancedFillOrderRenderTests
{
    private const int Dim = 96;
    private const string Arrow = "M0,6 L10,6 L10,0 L20,10 L10,20 L10,14 L0,14 Z";

    private static TestControl Placed(Rect bounds) =>
        new() { Bounds = bounds, RenderSize = new Size<double>(bounds.Width, bounds.Height) };

    private static Color Pixel(OffscreenTestRenderer renderer, int x, int y)
    {
        using var img = renderer.RenderTarget.ResolveTexture.ToImage();
        var bytes = new byte[(int)img.TotalSizeInBytes];
        Marshal.Copy(img.DataPointer, bytes, 0, bytes.Length);
        var at = (y * Dim + x) * 4;
        return new Color(bytes[at + 2], bytes[at + 1], bytes[at]);
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public void AShapeOfAFormDrawnBefore_LeavesTheNextOfItsFormOverWhatItCovers(bool addedLater, bool pastItsBox)
    {
        var device = GpuTestDevice.Device;
        using var renderer = new OffscreenTestRenderer(device, new RenderUnitFactory(device, new StubResourceFactory()), Dim, Dim)
        {
            ClearColor = Colors.Black
        };

        var first = new GeometryParser().Parse(Arrow);
        var second = new GeometryParser().Parse(Arrow);
        var under = Matrix4x4.CreateTranslation<float>(50, 50, 0);
        // A shape of another form between them - a breakpoint's dot under the stop's arrow.
        var dot = new EllipseGeometry(new Rect(46, 46, 28, 28));
        var stage = Placed(new Rect(0, 0, Dim, Dim));
        // Past its box: an element of no size of its own, drawing where it stands - what it draws is what counts.
        var marks = Placed(pastItsBox ? new Rect(0, 0, 0, 0) : new Rect(0, 0, Dim, Dim));
        stage.Add(marks);

        void Draw(bool withFirst) => marks.RenderAction = s =>
        {
            if (withFirst)
                s.DrawGeometry(Brushes.Lime, first);
            s.DrawGeometry(Brushes.Red, dot);
            s.DrawGeometry(Brushes.Yellow, second, null, under);
        };

        var root = new VisualRoot(stage, Dim, Dim);
        Draw(!addedLater);
        Assert.That(renderer.RenderFrame(root), Is.True);
        RenderDirty.Clear();
        if (addedLater)
        {
            Draw(true);
            marks.Invalidate();
            Assert.That(renderer.RenderFrame(root), Is.True);
            RenderDirty.Clear();
        }

        var over = Pixel(renderer, 50 + 12, 50 + 10);
        var away = Pixel(renderer, 12, 10);
        Assert.Multiple(() =>
        {
            Assert.That(over, Is.EqualTo(new Color(255, 255, 0)), "the second arrow over the dot it was drawn after");
            Assert.That(away.G, Is.GreaterThan(200), $"the first arrow where it was drawn: {away}");
        });
    }

    // The unit factory needs one, but nothing here draws a texture or text.
    private sealed class StubResourceFactory : IResourceFactory
    {
        public uint MaxTextureDimension => uint.MaxValue;
        public uint MaxTextureArrayLayers => uint.MaxValue;

        public ITexture CreateTexture(TextureDescription description, byte[] pixelData) => throw new NotSupportedException();
        public ITexture CreateTextureArray(TextureDescription description, IReadOnlyList<byte[]> layers) => throw new NotSupportedException();
        public ITexture ImportSharedSurface(SharedSurfaceDescriptor descriptor) => throw new NotSupportedException();
        public IRenderTarget CreateRenderTarget(uint width, uint height, MSAALevel msaa, SurfaceFormat format, ImageLayout desiredLayout) => throw new NotSupportedException();
        public FontRenderer GetFontRenderer(IGraphicsDevice graphicsDevice) => throw new NotSupportedException();
    }
}
