using System;
using System.Runtime.InteropServices;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

// A particle view drawn as a window draws it: its burst stands where the view is laid out, not at the window's corner.
[TestFixture]
[Category("Gpu")]
public class ParticleViewRenderTests
{
    private const int Width = 128;
    private const int Height = 64;
    private const int ViewWidth = 30;

    private OffscreenTestRenderer _renderer;

    [OneTimeSetUp]
    public void CreateRenderer()
    {
        var device = GpuTestDevice.Device;
        _renderer = new OffscreenTestRenderer(device, new RenderUnitFactory(device, new DeviceResourceFactory(device)), Width,
            Height)
        {
            ClearColor = Colors.Black
        };
    }

    [OneTimeTearDown]
    public void DisposeRenderer()
    {
        _renderer?.Dispose();
        _renderer = null;
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ABurst_StandsWhereTheViewIsLaidOut(bool inRoundedBorder)
    {
        var sparks = new ParticleView
        {
            Width = ViewWidth, Height = 10, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var cell = new Grid { Width = Width, Height = Height };
        cell.Children.Add(sparks);
        IUIComponent content = inRoundedBorder
            ? new Adamantium.UI.Controls.Decorators.Border
            {
                Child = cell, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromRgba(16, 16, 20)),
            }
            : cell;
        var root = new VisualRoot(content, Width, Height);
        ((IMeasurableComponent)root).Measure(new Size<double>(Width, Height));
        ((IMeasurableComponent)root).Arrange(new Rect(0, 0, Width, Height));
        sparks.Burst(100);

        Assert.That(_renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();

        Assert.That(LitMiddle(), Is.EqualTo(Width - ViewWidth / 2.0).Within(ViewWidth / 2.0));
    }

    // The mean column of the lit pixels.
    private double LitMiddle()
    {
        using var img = _renderer.RenderTarget.ResolveTexture.ToImage();
        var pixels = new byte[(int)img.TotalSizeInBytes];
        Marshal.Copy(img.DataPointer, pixels, 0, pixels.Length);
        double sum = 0;
        var count = 0;
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var at = (y * Width + x) * 4;
                if (pixels[at] + pixels[at + 1] + pixels[at + 2] > 150)
                {
                    sum += x;
                    count++;
                }
            }
        }

        Assert.That(count, Is.GreaterThan(10), "no burst was drawn");
        return sum / count;
    }
}
