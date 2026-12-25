using System;
using System.Runtime.InteropServices;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Drawings;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Rendering;
using Adamantium.UI.Core.TypeParsers;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

/// <summary>The edge of a filled path has no pixels of its own beside it, wherever it falls on the pixels: the sign of a
/// warning had a column of them, its edge passing through the very point a tile's winding is carried to.</summary>
[TestFixture]
[Category("Gpu")]
public class FillEdgeRenderTests
{
    private const int Dim = 80;

    [Test]
    public void ATriangle_HasNothingBesideItsEdges([Values(16, 20, 24, 32, 48, 64)] int side,
        [Values(0.0, 0.25, 0.5, 0.75)] double shift)
    {
        var pixels = Draw(side, shift);

        Assert.Multiple(() =>
        {
            for (var y = 0; y < Dim; y++)
            {
                Assert.That(CountRuns(pixels, y), Is.LessThanOrEqualTo(1), $"row {y} is one run");
            }
        });
    }

    private static int CountRuns(byte[] pixels, int y)
    {
        var runs = 0;
        var wasCovered = false;
        for (var x = 0; x < Dim; x++)
        {
            var isCovered = pixels[(y * Dim + x) * 4] > 8;
            if (isCovered && !wasCovered) runs++;
            wasCovered = isCovered;
        }

        return runs;
    }

    private static byte[] Draw(int side, double shift)
    {
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new DeviceResourceFactory(device));
        using var renderer = new OffscreenTestRenderer(device, factory, Dim, Dim) { ClearColor = Colors.Black };
        var sign = new GeometryDrawing
        {
            Geometry = new GeometryParser().Parse("M8,0.5 L16,15.5 L0,15.5 Z"), Brush = Brushes.White
        };
        var root = new VisualRoot(new Image
        {
            Source = new DrawingImage { Drawing = sign }, Width = side, Height = side, Margin = new Thickness(shift + 2),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
        }, Dim, Dim);
        ((IMeasurableComponent)root).Measure(new Size<double>(Dim, Dim));
        ((IMeasurableComponent)root).Arrange(new Rect(0, 0, Dim, Dim));
        Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");

        using var image = renderer.RenderTarget.ResolveTexture.ToImage();
        var pixels = new byte[(int)image.TotalSizeInBytes];
        Marshal.Copy(image.DataPointer, pixels, 0, pixels.Length);
        return pixels;
    }
}
