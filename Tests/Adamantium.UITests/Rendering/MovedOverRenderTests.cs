using System;
using System.Runtime.InteropServices;
using System.Threading;
using Adamantium.Graphics;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

// A frame is recorded with its shapes apart, where their order does not matter; one then moves over another.
[TestFixture]
[Category("Gpu")]
public class MovedOverRenderTests
{
    private const int Dim = 96;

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
    public void ASlidingElement_CoversWhatWasDrawnBeforeIt_AllTheWay()
    {
        Add(Disc(Brushes.Lime), 0);
        var wing = Add(Square(Brushes.Red), 48);
        Slide(wing, -48);

        Draw();
        Assert.That(PixelAt(28), Is.EqualTo(Green), "the disc alone");
        Thread.Sleep(700);
        Draw();

        Assert.That(PixelAt(28), Is.EqualTo(Red));
    }

    [Test]
    public void ASlidingElement_GoesUnderWhatIsDrawnAfterIt_AllTheWay()
    {
        var wing = Add(Disc(Brushes.Lime), 48);
        Add(Square(Brushes.Red), 0);
        Slide(wing, -48);

        Draw();
        Thread.Sleep(700);
        Draw();

        Assert.That(PixelAt(28), Is.EqualTo(Red));
        Assert.That(PixelAt(38), Is.EqualTo(Green), "it has moved");
    }

    [Test]
    public void OnceDrawnApart_ASlidingElement_IsOnlyReplaced()
    {
        Add(Disc(Brushes.Lime), 0);
        Slide(Add(Square(Brushes.Red), 48), -48);
        Draw();
        Thread.Sleep(600);
        Draw();
        Assert.That(_renderer.Cache.LastFrameReplayed, Is.False, "the frame in which it meets the disc is recorded anew");

        for (var frame = 0; frame < 3; frame++)
        {
            Thread.Sleep(20);
            Draw();
            Assert.That(_renderer.Cache.LastFrameReplayed, Is.True);
        }
    }

    [Test]
    public void ASlideThatMeetsNothing_IsOnlyReplaced()
    {
        Add(Disc(Brushes.Lime), 0);
        Slide(Add(Square(Brushes.Red), 48), 12);
        Draw();
        Thread.Sleep(300);
        Draw();

        Assert.That(_renderer.Cache.LastFrameReplayed, Is.True);
    }

    [Test]
    public void AnElementMovedStepByStep_CoversWhatWasDrawnBeforeIt()
    {
        Add(Disc(Brushes.Lime), 0);
        var wing = Add(Square(Brushes.Red), 48);
        Draw();

        for (var x = 40; x >= 0; x -= 8)
        {
            wing.Bounds = new Rect(x, 32, 32, 32);
            Draw();
        }

        Assert.That(PixelAt(28), Is.EqualTo(Red));
    }

    private const uint Red = 0xFFFF0000;
    private const uint Green = 0xFF00FF00;

    private static TestControl Disc(Brush brush) =>
        new() { RenderAction = session => session.DrawEllipse(new Rect(0, 0, 32, 32), brush, 0, 360, EllipseType.Sector) };

    private static TestControl Square(Brush brush) =>
        new() { RenderAction = session => session.DrawRectangle(brush, new Rect(0, 0, 32, 32)) };

    private TestControl Add(TestControl control, double x)
    {
        control.Bounds = new Rect(x, 32, 32, 32);
        control.RenderSize = new Size<double>(32, 32);
        control.RenderTransform = new Transform();
        _root.Add(control);
        return control;
    }

    private static void Slide(TestControl control, double by)
    {
        new Animation
        {
            Duration = TimeSpan.FromSeconds(1),
            KeyFrames =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter("TranslateX", 0.0) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter("TranslateX", by) } }
            }
        }.Apply((Transform)control.RenderTransform);
        TreeLoop.Compositor.StartPending();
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
