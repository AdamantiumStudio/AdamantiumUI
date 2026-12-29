using System;
using System.Runtime.InteropServices;
using Adamantium.Graphics;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

// What is hidden draws nothing but has its place in the order, and is drawn there once it is shown.
[TestFixture]
[Category("Gpu")]
public class RaisedSiblingRenderTests
{
    private const int Dim = 96;
    private const uint Red = 0xFFFF0000;

    private OffscreenTestRenderer _renderer;
    private TestRoot _root;

    [SetUp]
    public void SetUp()
    {
        TreeLoop.Animations.Reset();
        var device = GpuTestDevice.Device;
        _renderer = new OffscreenTestRenderer(device, new RenderUnitFactory(device, new DeviceResourceFactory(device)), Dim, Dim)
        {
            ClearColor = Colors.Black
        };
        _root = new TestRoot(Dim, Dim);
    }

    [TearDown]
    public void TearDown()
    {
        _renderer.Dispose();
        TreeLoop.Animations.Reset();
    }

    [Test]
    public void ANewcomerPlacedBesideAHiddenSibling_IsOnTheSideOfItThatTheTreeSays()
    {
        var first = Plate(Brushes.Lime);
        var hidden = Plate(Brushes.Blue);
        var newcomer = Plate(Brushes.Red);
        hidden.Visibility = Visibility.Hidden;
        newcomer.Visibility = Visibility.Collapsed;
        foreach (var plate in new[] { first, hidden, newcomer })
        {
            _root.Add(plate);
            Place(plate, 0, Dim);
        }

        for (var frame = 0; frame < 3; frame++)
        {
            Draw();
        }

        newcomer.Visibility = Visibility.Visible;
        Draw();
        hidden.Visibility = Visibility.Visible;
        Draw();

        Assert.That(PixelAt(48), Is.EqualTo(Red));
    }

    // The page may be given its place before the tile, or after it.
    [Test]
    public void APageThatCameInHidden_AsATileWasRaised_CoversEveryTileWhenItIsShown([Values] bool pageFirst)
    {
        var board = new TestControl();
        Place(board, 0, Dim);
        var tiles = new TestControl[4];
        for (var i = 0; i < tiles.Length; i++)
        {
            tiles[i] = Plate(Brushes.Lime);
            board.Add(tiles[i]);
            Place(tiles[i], i * 24, 20);
        }

        var page = Plate(Brushes.Red);
        page.Visibility = Visibility.Collapsed;
        _root.Add(board);
        _root.Add(page);
        Place(page, 0, Dim);
        for (var frame = 0; frame < 3; frame++)
        {
            Draw();
        }

        if (pageFirst)
        {
            page.Visibility = Visibility.Hidden;
            tiles[1].ZIndex = 1;
        }
        else
        {
            tiles[1].ZIndex = 1;
            page.Visibility = Visibility.Hidden;
        }

        Draw();
        page.Visibility = Visibility.Visible;
        Draw();

        Assert.That((PixelAt(10), PixelAt(34), PixelAt(58), PixelAt(82)), Is.EqualTo((Red, Red, Red, Red)));
    }

    private static TestControl Plate(Brush brush)
    {
        var plate = new TestControl();
        plate.RenderAction = session => session.DrawRectangle(brush,
            new Rect(0, 0, plate.RenderSize.Width, plate.RenderSize.Height));
        return plate;
    }

    private static void Place(TestControl control, double x, double width)
    {
        control.Bounds = new Rect(x, 0, width, Dim);
        control.RenderSize = new Size<double>(width, Dim);
        control.RenderTransform = new Transform();
    }

    private void Draw()
    {
        Assert.That(_renderer.RenderFrame(_root), Is.True);
        TreeLoop.MarksOf(_root).Clear();
    }

    private uint PixelAt(int x)
    {
        using var image = _renderer.RenderTarget.ResolveTexture.ToImage();
        return (uint)Marshal.ReadInt32(image.DataPointer, (48 * Dim + x) * 4);
    }
}
