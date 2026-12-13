using System;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Rendering;
using Adamantium.UI.Rendering.RenderUnits;
using Adamantium.Vulkan.Core;
using NUnit.Framework;
using Image = Adamantium.Imaging.Image;

namespace Adamantium.UITests.Rendering;

// A clip inside an element turned in depth cuts where its edge shows - a trapezoid - not along the screen's box around
// it: what overflows the clip stays hidden on the side that leans away.
[TestFixture]
[Category("Gpu")]
public class PerspectiveClipRenderTests
{
    private const int Width = 200;
    private const int Height = 200;
    private const double ViewportHeight = Height * 0.3;

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void WhatOverflowsAClip_InAnElementTurnedInDepth_StaysHidden(bool motionNode, bool turnedAfterDrawn)
    {
        var device = GpuTestDevice.Device;
        var root = new TestRoot(Width, Height);
        var turned = new TestControl { IsRenderMotionNode = motionNode };
        turned.Bounds = new Rect(0, 0, Width, Height);
        turned.RenderSize = new Size<double>(Width, Height);
        var transform = new Transform
        {
            RotationY = turnedAfterDrawn ? 0 : 50, Perspective = Width * 1.5, RotationCenterX = Width / 2.0, RotationCenterY = Height / 2.0
        };
        turned.RenderTransform = transform;
        // A scroll viewer's viewport: the top part, its bottom edge above the middle the element turns about, holding
        // content as tall as the whole element.
        var viewport = new TestControl { ClipToBounds = true };
        viewport.Bounds = new Rect(0, 0, Width, ViewportHeight);
        viewport.RenderSize = new Size<double>(Width, ViewportHeight);
        var content = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, Width, Height)) };
        content.Bounds = new Rect(0, 0, Width, Height);
        content.RenderSize = new Size<double>(Width, Height);
        viewport.Add(content);
        turned.Add(viewport);
        root.Add(turned);

        var factory = new RenderUnitFactory(device, new GlyphsOnlyResourceFactory());
        using var renderer = new OffscreenTestRenderer(device, factory, Width, Height) { ClearColor = Colors.Blue };
        renderer.RenderFrame(root);
        if (turnedAfterDrawn)
        {
            // As a cube turns its face: the frame drawn face-on, the turn a matrix of the moving node.
            transform.RotationY = 50;
        }

        renderer.RenderFrame(root);
        renderer.RenderFrame(root);

        // Just under the clip's bottom edge on each side: on the side leaning away, that is above the near side's bottom,
        // inside the screen's box around the clip.
        var matrix = transform.Matrix.As<float>();
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"pclip_{Guid.NewGuid():N}.png");
        renderer.Save(path, ImageFileType.Png);
        uint near, far, inside;
        try
        {
            using var image = Image.Load(path);
            var pixels = image.GetPixelBuffer(0, 0);
            near = Pixel(pixels, matrix, 10, ViewportHeight + 6);
            far = Pixel(pixels, matrix, Width - 10, ViewportHeight + 6);
            inside = Pixel(pixels, matrix, Width / 2.0, ViewportHeight / 2);
        }
        finally
        {
            System.IO.File.Delete(path);
        }

        Assert.Multiple(() =>
        {
            Assert.That(IsRed(inside), Is.True, "precondition: the content shows inside the clip");
            Assert.That(IsRed(near), Is.False, "hidden past the clip on the near side");
            Assert.That(IsRed(far), Is.False, "hidden past the clip on the side leaning away");
        });
    }

    // Turned and then face-on again, its clip is a box on the screen once more: nothing it shows is cut by the plane it
    // was turned on.
    [Test]
    public void AClipFaceOnAgain_CutsNoMoreThanItsBox()
    {
        var device = GpuTestDevice.Device;
        var root = new TestRoot(Width, Height);
        var turned = new TestControl { IsRenderMotionNode = true };
        turned.Bounds = new Rect(0, 0, Width, Height);
        turned.RenderSize = new Size<double>(Width, Height);
        var transform = new Transform
        {
            RotationY = 50, Perspective = Width * 1.5, RotationCenterX = Width / 2.0, RotationCenterY = Height / 2.0
        };
        turned.RenderTransform = transform;
        var viewport = new TestControl { ClipToBounds = true };
        viewport.Bounds = new Rect(0, 0, Width, ViewportHeight);
        viewport.RenderSize = new Size<double>(Width, ViewportHeight);
        var content = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, Width, Height)) };
        content.Bounds = new Rect(0, 0, Width, Height);
        content.RenderSize = new Size<double>(Width, Height);
        viewport.Add(content);
        turned.Add(viewport);
        root.Add(turned);

        var factory = new RenderUnitFactory(device, new GlyphsOnlyResourceFactory());
        using var renderer = new OffscreenTestRenderer(device, factory, Width, Height) { ClearColor = Colors.Blue };
        renderer.RenderFrame(root);
        transform.RotationY = 0;
        transform.Perspective = 0;
        renderer.RenderFrame(root);
        renderer.RenderFrame(root);

        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"pclip_{Guid.NewGuid():N}.png");
        renderer.Save(path, ImageFileType.Png);
        try
        {
            using var image = Image.Load(path);
            var pixels = image.GetPixelBuffer(0, 0);
            Assert.Multiple(() =>
            {
                Assert.That(IsRed(pixels.GetPixel<uint>(6, (int)ViewportHeight - 4)), Is.True, "a corner it shows");
                Assert.That(IsRed(pixels.GetPixel<uint>(Width - 6, (int)ViewportHeight - 4)), Is.True, "the other one");
                Assert.That(IsRed(pixels.GetPixel<uint>(Width / 2, (int)ViewportHeight + 6)), Is.False, "cut below it");
            });
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    private static uint Pixel(PixelBuffer pixels, Matrix4x4F matrix, double x, double y)
    {
        var at = Vector3F.TransformCoordinate(new Vector3F((float)x, (float)y, 0), matrix);
        return pixels.GetPixel<uint>(Math.Clamp((int)at.X, 0, Width - 1), Math.Clamp((int)at.Y, 0, Height - 1));
    }

    private static bool IsRed(uint pixel) => (pixel & 0xFF) > 180 && ((pixel >> 16) & 0xFF) < 80;
}
