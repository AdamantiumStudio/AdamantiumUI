using System;
using System.Threading;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Rendering;
using Adamantium.UI.Rendering.RenderUnits;
using Adamantium.Vulkan.Core;
using NUnit.Framework;
using Image = Adamantium.Imaging.Image;

namespace Adamantium.UITests.Rendering;

// The claim the compositor is FOR, tested where it can't be faked: on the GPU, with the loop thread doing nothing at all.
//
// Every headless test of the compositor can only show that some numbers changed. This one shows that the PIXELS moved - the
// production RenderCache, the real transform table, the retained instances - while AnimationManager was never ticked once.
// That is the whole promise: a theme cascade holds the loop thread for a second, and the spinner keeps turning anyway.
[TestFixture]
[Category("Gpu")]
public class CompositorRenderTests
{
    private IGraphicsDevice _device;

    // Clean before as well as after: these count what the compositor runs, and a fixture before them may have left a
    // slide of its own running.
    [SetUp]
    public void SetUp()
    {
        TreeLoop.Animations.Reset();
        _device = GpuTestDevice.Device;
    }

    [TearDown]
    public void TearDown() => TreeLoop.Animations.Reset();

    // A cache that draws only when asked - the one every snapshot shares - has no next frame soon, so whatever it remembers
    // about the frame it just drew outlives the tree it drew. It kept the elements the compositor moved, and held a page
    // that had long been thrown away.
    [Test]
    public void ACacheRemembersNothingOfAMovedElementOnceItsFrameAndUnitsAreDone()
    {
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64);

        var root = new TestRoot(64, 64);
        var control = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 16, 16)) };
        control.Bounds = new Rect(0, 24, 16, 16);
        control.RenderSize = new Size<double>(16, 16);
        var transform = new Transform();
        control.RenderTransform = transform;
        root.Add(control);

        new Animation
        {
            Duration = TimeSpan.FromSeconds(1),
            KeyFrames =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter("TranslateX", 0.0) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter("TranslateX", 32.0) } }
            }
        }.Apply(transform);
        TreeLoop.Compositor.StartPending();

        Assert.That(renderer.RenderFrame(root), Is.True);
        Assert.That(Held(renderer.Cache, "_compositedFallback"), Is.EqualTo(1), "the frame must have composited the slide");
        Assert.That(Held(renderer.Cache, "_compositedOwners"), Is.Zero, "what moved THIS frame is forgotten with the frame");
        Assert.That(Held(renderer.Cache, "_compositedBuf"), Is.Zero, "...and so is what played");

        renderer.Cache.DisposeUnits();

        Assert.That(Held(renderer.Cache, "_compositedFallback"), Is.Zero, "...and the rest goes with the tree's units");
    }

    private static int Held(RenderCache cache, string field)
    {
        var held = typeof(RenderCache)
            .GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .GetValue(cache);
        return (int)held.GetType().GetProperty("Count").GetValue(held);
    }

    [Test]
    public void TheRenderThreadMovesTheElementWhileTheLoopThreadDoesNothing()
    {
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.CornflowerBlue };

        // A 16x16 red square at the left edge, which the animation slides 32 px to the right over one second.
        var root = new TestRoot(64, 64);
        var control = new TestControl
        {
            RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 16, 16))
        };
        control.Bounds = new Rect(0, 24, 16, 16);
        control.RenderSize = new Size<double>(16, 16);

        var transform = new Transform();
        control.RenderTransform = transform;
        root.Add(control);

        var slide = new Animation
        {
            Duration = TimeSpan.FromSeconds(1),
            KeyFrames =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter("TranslateX", 0.0) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter("TranslateX", 32.0) } }
            }
        };
        slide.Apply(transform);
        TreeLoop.Compositor.StartPending();   // the frame that started it is recorded: its clock starts

        Assert.That(TreeLoop.Compositor.EntryFor(transform), Is.Not.Null, "the slide must be composited");

        Assert.That(renderer.RenderFrame(root), Is.True);
        var first = Sample(renderer, out var bg);

        // The loop thread is STALLED here: no TreeLoop.Animations.Tick, no layout, no re-record of our own doing. Only time
        // passes - and the only thing that may act on it is the render thread.
        Thread.Sleep(400);

        Assert.That(renderer.RenderFrame(root), Is.True);
        var second = Sample(renderer, out _);

        Assert.That(first.Left, Is.Not.EqualTo(bg), "the square starts at the left");
        Assert.That(first.Right, Is.EqualTo(bg), "...and nothing is on the right yet");

        Assert.That(second.Right, Is.Not.EqualTo(bg),
            "after 400 ms the render thread must have slid the square right - with the loop thread never ticked");

        // The square has visibly moved ~13 px, yet the PROPERTY is still where the animation started (it is written only by
        // a loop tick, and there was none). So nothing but the compositor can have moved those pixels - which is the claim.
        Assert.That(transform.TranslateX, Is.LessThan(1.0),
            "the property must NOT have advanced: only the render thread moved the square");
    }

    // A rounded clip slides with the element whose clip it is: what it holds is cut by the same arc all the way.
    [Test]
    public void ARoundedClipSlides_WithTheElementTheRenderThreadMoves()
    {
        using var renderer = new OffscreenTestRenderer(_device, new RenderUnitFactory(_device, new StubResourceFactory()), 64, 64)
        {
            ClearColor = Colors.Black
        };
        var transform = new Transform();
        var card = new Adamantium.UI.Controls.Decorators.Border
        {
            UIContext = TreeLoop.Context,
            Width = 24,
            Height = 24,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new Adamantium.ProceduralGeometry.CornerRadius(12),
            ClipToBounds = true,
            RenderTransform = transform,
            Child = new Adamantium.UI.Controls.Decorators.Border { Background = Brushes.Red }
        };
        var root = new VisualRoot(card, 64, 64);
        ((IMeasurableComponent)root).Measure(new Size<double>(64, 64));
        ((IMeasurableComponent)root).Arrange(new Rect(0, 0, 64, 64));

        new Animation
        {
            Duration = TimeSpan.FromSeconds(1),
            KeyFrames =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter("TranslateX", 0.0) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter("TranslateX", 32.0) } }
            }
        }.Apply(transform);
        TreeLoop.Compositor.StartPending();
        Assert.That(TreeLoop.Compositor.EntryFor(transform), Is.Not.Null, "the slide must be composited");

        Assert.That(renderer.RenderFrame(root), Is.True);
        var before = LitPixels(renderer, out var startsAt);
        TreeLoop.MarksOf(root).Clear();
        for (var frame = 0; frame < 2; frame++)
        {
            Thread.Sleep(150);
            Assert.That(renderer.RenderFrame(root), Is.True);
        }

        var after = LitPixels(renderer, out var movedTo);
        Assert.Multiple(() =>
        {
            Assert.That(before, Is.InRange(400, 500), "a disc 24 across");
            Assert.That(after, Is.EqualTo(before).Within(40), "the same disc further right");
            Assert.That(movedTo, Is.GreaterThan(startsAt + 4), "it moved");
        });
    }

    private static int LitPixels(OffscreenTestRenderer renderer, out int left)
    {
        left = int.MaxValue;
        using var image = renderer.RenderTarget.ResolveTexture.ToImage();
        var pixels = new byte[(int)image.TotalSizeInBytes];
        System.Runtime.InteropServices.Marshal.Copy(image.DataPointer, pixels, 0, pixels.Length);
        var lit = 0;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i] + pixels[i + 1] + pixels[i + 2] <= 120) continue;

            lit++;
            left = Math.Min(left, i / 4 % 64);
        }

        return lit;
    }

    // A sliding tab carries its close glyph: a stroke, drawn per unit by a CHILD of the element the compositor moves. The
    // render thread must take it along with the fill, not leave it where the loop last recorded it.
    [Test]
    public void TheRenderThreadMovesAChildsStrokeWithItsSlidingParent()
    {
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.Black };

        var root = new TestRoot(64, 64);
        var tab = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Blue, new Rect(0, 0, 24, 16)) };
        tab.Bounds = new Rect(0, 24, 24, 16);
        tab.RenderSize = new Size<double>(24, 16);
        var transform = new Transform();
        tab.RenderTransform = transform;
        root.Add(tab);

        var bar = new StreamGeometry();
        bar.Open().BeginFigure(new Vector2<double>(6, 0), false, false).LineTo(new Vector2<double>(6, 16), true);
        var pen = new Pen(Brushes.Red, 4);
        var glyph = new TestControl { RenderAction = s => s.DrawGeometry(null, bar, pen) };
        glyph.Bounds = new Rect(12, 0, 12, 16);
        glyph.RenderSize = new Size<double>(12, 16);
        tab.Add(glyph);

        new Animation
        {
            Duration = TimeSpan.FromSeconds(1),
            KeyFrames =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter("TranslateX", 0.0) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter("TranslateX", 32.0) } }
            }
        }.Apply(transform);
        TreeLoop.Compositor.StartPending();

        Assert.That(renderer.RenderFrame(root), Is.True);
        var before = Row(renderer, 32);
        Thread.Sleep(400);
        Assert.That(renderer.RenderFrame(root), Is.True);
        var after = Row(renderer, 32);

        // Where the FILL starts - blue, which the red stroke never is - then the stroke's middle, 18 px into the tab.
        var fillBefore = Array.FindIndex(before, p => Blue(p) > 128);
        var fillAfter = Array.FindIndex(after, p => Blue(p) > 128);
        Assert.That(fillAfter - fillBefore, Is.GreaterThan(4), "the render thread must have slid the tab");
        Assert.That(Red(before[fillBefore + 18]), Is.GreaterThan(Blue(before[fillBefore + 18])), "the stroke starts in the tab");
        Assert.That(Red(after[fillAfter + 18]), Is.GreaterThan(Blue(after[fillAfter + 18])),
            "the glyph's stroke must have slid as far as the tab's fill, not left the fill showing where it went");
    }

    // A list inside a sliding view: a motion node of its own the compositor does not animate, holding a fill and a
    // stroke. Its slot holds its own world, so the slide has to be carried into it, or its whole content stays behind.
    [Test]
    public void TheRenderThreadCarriesANodeInsideTheSlidingOne()
    {
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.Black };

        var root = new TestRoot(64, 64);
        var view = new TestControl();
        view.Bounds = new Rect(0, 24, 24, 16);
        view.RenderSize = new Size<double>(24, 16);
        var transform = new Transform();
        view.RenderTransform = transform;
        root.Add(view);

        var list = new TestControl { IsRenderMotionNode = true };
        list.Bounds = new Rect(0, 0, 24, 16);
        list.RenderSize = new Size<double>(24, 16);
        view.Add(list);

        var row = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Blue, new Rect(0, 0, 24, 16)) };
        row.Bounds = new Rect(0, 0, 24, 16);
        row.RenderSize = new Size<double>(24, 16);
        list.Add(row);

        var bar = new StreamGeometry();
        bar.Open().BeginFigure(new Vector2<double>(6, 0), false, false).LineTo(new Vector2<double>(6, 16), true);
        var pen = new Pen(Brushes.Red, 4);
        var glyph = new TestControl { RenderAction = s => s.DrawGeometry(null, bar, pen) };
        glyph.Bounds = new Rect(12, 0, 12, 16);
        glyph.RenderSize = new Size<double>(12, 16);
        list.Add(glyph);

        new Animation
        {
            Duration = TimeSpan.FromSeconds(1),
            KeyFrames =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter("TranslateX", 0.0) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter("TranslateX", 32.0) } }
            }
        }.Apply(transform);
        TreeLoop.Compositor.StartPending();

        Assert.That(renderer.RenderFrame(root), Is.True);
        var before = Row(renderer, 32);
        Thread.Sleep(400);
        Assert.That(renderer.RenderFrame(root), Is.True);
        var after = Row(renderer, 32);

        var fillBefore = Array.FindIndex(before, p => Blue(p) > 128);
        var fillAfter = Array.FindIndex(after, p => Blue(p) > 128);
        Assert.That(fillAfter - fillBefore, Is.GreaterThan(4), "the list's row must have slid with the view");
        Assert.That(Red(after[fillAfter + 18]), Is.GreaterThan(Blue(after[fillAfter + 18])),
            "the list's stroke must have slid as far as its row");
    }

    // The read-back pixel's channels, red in the low byte.
    private static int Red(uint pixel) => (int)(pixel & 0xFF);

    private static int Blue(uint pixel) => (int)((pixel >> 16) & 0xFF);

    private static uint[] Row(OffscreenTestRenderer renderer, int y)
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"comp_{Guid.NewGuid():N}.png");
        renderer.Save(path, ImageFileType.Png);
        try
        {
            var px = Image.Load(path).GetPixelBuffer(0, 0);
            var row = new uint[64];
            for (var x = 0; x < 64; x++)
            {
                row[x] = px.GetPixel<uint>(x, y);
            }

            return row;
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    [Test]
    public void ItTurnsTheElementAboutItsOwnCenter_NotTheWindowOrigin()
    {
        // The compositor composes the element's matrix ITSELF - render transform about the origin, then the layout offset.
        // Get that composition wrong and the spinner does not merely stutter: it flies to the corner of the window, or turns
        // about a point it does not own. A rotating BAR pins it - a square would look the same whatever it turned about.
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.CornflowerBlue };

        var root = new TestRoot(64, 64);
        var control = new TestControl
        {
            RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 24, 8)),
            RenderTransformOrigin = new Vector2<double>(0.5, 0.5)   // its own center
        };
        control.Bounds = new Rect(20, 28, 24, 8);           // a 24x8 bar centered at (32,32) - NOT at the window origin
        control.RenderSize = new Size<double>(24, 8);

        var transform = new Transform();
        control.RenderTransform = transform;
        root.Add(control);

        // A full turn every FOUR seconds, so a quarter turn is a whole second away - far longer than a frame takes to
        // render and read back. The wait below then lands on the angle itself rather than on a hoped-for stopwatch reading.
        new Animation
        {
            Duration = TimeSpan.FromSeconds(4),
            IterationCount = double.PositiveInfinity,
            KeyFrames =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter("RotationAngle", 0.0) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter("RotationAngle", 360.0) } }
            }
        }.Apply(transform);
        TreeLoop.Compositor.StartPending();

        // Horizontal: (22,32) is inside the bar, (32,22) is above it.
        Assert.That(renderer.RenderFrame(root), Is.True);
        var flat = Probe(renderer, out var bg);
        Assert.That(flat.LeftOfCenter, Is.Not.EqualTo(bg), "the bar starts horizontal");
        Assert.That(flat.AboveCenter, Is.EqualTo(bg));

        // Wait for the ANGLE, not for a duration. Rendering a frame and reading it back costs a couple of hundred
        // milliseconds here, and pinning the test to a sleep instead of to the thing it asserts about is how a test starts
        // failing on a slower machine for no reason. The loop thread is still never ticked.
        var entry = TreeLoop.Compositor.EntryFor(transform);
        while (entry.Elapsed < 1.0) Thread.Sleep(5);   // a quarter of a four-second turn = 90 degrees

        Assert.That(renderer.RenderFrame(root), Is.True);
        var upright = Probe(renderer, out _);
        Assert.That(upright.AboveCenter, Is.Not.EqualTo(bg), "a quarter turn later the bar stands upright");
        Assert.That(upright.LeftOfCenter, Is.EqualTo(bg), "...and no longer reaches to its left");
    }

    [Test]
    public void TheRenderThreadRepaintsABrushOpacityWhileTheLoopThreadDoesNothing()
    {
        // The skeleton pulse, proven on the GPU: a shared brush's Opacity animates, and the units painting with it must be
        // re-baked - all on the render thread. Nothing about the element changes; the color lives entirely in the brush.
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.CornflowerBlue };

        // A wide opacity swing so the blended pixel shifts visibly; a 4-second period so a frame's render and copy (~200 ms)
        // is a small fraction of it and the two samples land at clearly different opacities.
        var brush = new SolidColorBrush(Colors.Red) { Opacity = 0.1 };
        var root = new TestRoot(64, 64);
        var control = new TestControl { RenderAction = s => s.DrawRectangle(brush, new Rect(0, 0, 40, 40)) };
        control.Bounds = new Rect(12, 12, 40, 40);
        control.RenderSize = new Size<double>(40, 40);
        root.Add(control);

        // Painted from code, the brush is no element's: the control drawing it is what the pulse plays for.
        new PulseAnimation { Property = "Opacity", Min = 0.1, Max = 0.9, Duration = System.TimeSpan.FromSeconds(4) }
            .Apply(brush, host: control);
        TreeLoop.Compositor.StartPending();
        Assert.That(TreeLoop.Compositor.EntryFor(brush), Is.Not.Null, "a brush-opacity pulse must be composited");

        Assert.That(renderer.RenderFrame(root), Is.True);
        var early = Center(renderer);

        // Wait for the opacity to climb toward its peak - by ELAPSED, not a fixed sleep, so the test isn't hostage to how
        // long a frame takes. The loop thread is never ticked.
        var entry = TreeLoop.Compositor.EntryFor(brush);
        while (entry.Elapsed < 1.8) Thread.Sleep(5);   // ~0.9 of a 4-second pulse to Max: near the top

        Assert.That(renderer.RenderFrame(root), Is.True);
        var high = Center(renderer);

        Assert.That(high, Is.Not.EqualTo(early),
            "a higher brush opacity must blend a redder pixel - re-baked by the render thread with the loop thread idle");
        Assert.That(brush.Opacity, Is.EqualTo(0.1),
            "and the LIVE brush opacity is untouched: paint is not mirrored, so only the compositor changed the picture");
    }

    [Test]
    public void TheRenderThreadFadesAnElementWhileTheLoopThreadDoesNothing()
    {
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.CornflowerBlue };

        var root = new TestRoot(64, 64);
        var control = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 40, 40)) };
        control.Bounds = new Rect(12, 12, 40, 40);
        control.RenderSize = new Size<double>(40, 40);
        root.Add(control);

        control.BeginAnimation(Adamantium.UI.Core.Controls.UIComponent.OpacityProperty,
            new DoubleAnimation { From = 0.1, To = 0.9, Duration = TimeSpan.FromSeconds(4) });
        var entry = TreeLoop.Compositor.EntryFor(control);
        Assert.That(entry?.Channel, Is.EqualTo(CompositorChannel.Opacity), "an element's fade must be composited");
        TreeLoop.Compositor.StartPending();

        Assert.That(renderer.RenderFrame(root), Is.True);
        var early = Center(renderer);

        while (entry.Elapsed < 1.5) Thread.Sleep(5);
        Assert.That(renderer.RenderFrame(root), Is.True);
        var later = Center(renderer);
        Assert.That(later, Is.Not.EqualTo(early), "the render thread faded the element with the loop thread never ticked");

        // A loop tick writes the same value into the property and marks the element; the render thread must keep fading
        // it afterwards rather than be pinned to what that tick wrote.
        TreeLoop.Animations.Tick(0.0);
        Assert.That(renderer.RenderFrame(root), Is.True);
        var mirrored = Center(renderer);

        while (entry.Elapsed < 3.0) Thread.Sleep(5);
        Assert.That(renderer.RenderFrame(root), Is.True);
        Assert.That(Center(renderer), Is.Not.EqualTo(mirrored), "after a loop tick the render thread still drives the fade");
    }

    [Test]
    public void AChildAddedUnderAHiddenParent_IsNotDrawn()
    {
        TreeLoop.Animations.Reset();
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        // Not black: a frame of one color is saved in a form the loader does not read.
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.Navy };

        var root = new TestRoot(64, 64);
        var page = new TestControl();
        page.Bounds = new Rect(0, 0, 64, 64);
        page.RenderSize = new Size<double>(64, 64);
        var first = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 16, 16)) };
        first.Bounds = new Rect(4, 4, 16, 16);
        first.RenderSize = new Size<double>(16, 16);
        page.Add(first);
        root.Add(page);
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();

        page.Visibility = Visibility.Hidden;
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();

        var late = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 16, 16)) };
        late.Bounds = new Rect(24, 24, 16, 16);
        late.RenderSize = new Size<double>(16, 16);
        page.Add(late);
        Assert.That(renderer.RenderFrame(root), Is.True);

        var (before, added) = RedAt(renderer, (12, 12), (32, 32));
        Assert.That(before, Is.Zero, "the hidden page draws nothing");
        Assert.That(added, Is.Zero, "...nor a child added to it while hidden");

        TreeLoop.MarksOf(root).Clear();
        page.Visibility = Visibility.Visible;
        Assert.That(renderer.RenderFrame(root), Is.True);

        (before, added) = RedAt(renderer, (12, 12), (32, 32));
        Assert.That(before, Is.EqualTo(255), "shown again, the page draws");
        Assert.That(added, Is.EqualTo(255), "...the child added while it was hidden too");
    }

    // A spinner left turning under a collapsed parent - a browser tab's busy ring once the page has loaded. The render
    // thread must not put the hidden spinner's snapshot back from the stand-in kept for a re-capture, and then read its
    // chain live off the interface thread: what it read there, mid-layout, it kept.
    [Test]
    public void ASpinnerTurningUnderACollapsedParent_IsNotReadLive()
    {
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64);

        var root = new TestRoot(64, 64);
        var page = new TestControl();
        page.Bounds = new Rect(0, 0, 64, 64);
        page.RenderSize = new Size<double>(64, 64);
        var spinner = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 16, 16)) };
        spinner.Bounds = new Rect(24, 24, 16, 16);
        spinner.RenderSize = new Size<double>(16, 16);
        var spin = new Transform();
        spinner.RenderTransform = spin;
        page.Add(spinner);
        root.Add(page);

        new Animation
        {
            Duration = TimeSpan.FromSeconds(1),
            IterationCount = double.PositiveInfinity,
            KeyFrames =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter("RotationAngle", 0.0) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter("RotationAngle", 360.0) } }
            }
        }.Apply(spin);
        TreeLoop.Compositor.StartPending();
        Assert.That(renderer.RenderFrame(root), Is.True);
        Assert.That(Held(renderer.Cache, "_compositedFallback"), Is.EqualTo(1), "the spin must be composited");

        page.Visibility = Visibility.Collapsed;
        Assert.That(renderer.RenderFrame(root), Is.True);
        Assert.That(renderer.RenderFrame(root), Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(renderer.Cache.IsReadLive(page), Is.False, "the collapsed parent was read off the interface thread");
            Assert.That(renderer.Cache.IsReadLive(spinner), Is.False);
            Assert.That(Held(renderer.Cache, "_compositedFallback"), Is.Zero, "the hidden spinner is still kept to be turned");
        });
    }

    // The compositor plays every window's animations; a cache that never drew the owner leaves its slide alone - it is not
    // read live to be sorted, nor kept to be moved.
    [Test]
    public void ACacheThatDoesNotDrawTheOwner_LeavesItsAnimationsAlone()
    {
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var drawing = new OffscreenTestRenderer(_device, factory, 64, 64);
        using var other = new OffscreenTestRenderer(_device, factory, 64, 64);

        var root = new TestRoot(64, 64);
        var moving = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 16, 16)) };
        moving.Bounds = new Rect(0, 24, 16, 16);
        moving.RenderSize = new Size<double>(16, 16);
        var transform = new Transform();
        moving.RenderTransform = transform;
        root.Add(moving);
        var elsewhere = new TestRoot(64, 64);
        elsewhere.Add(new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Blue, new Rect(0, 0, 8, 8)) });

        // A second slide of the same window: with two, the animations are sorted, and the sort is what read them.
        var second = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 8, 8)) };
        second.Bounds = new Rect(0, 4, 8, 8);
        second.RenderSize = new Size<double>(8, 8);
        var secondTransform = new Transform();
        second.RenderTransform = secondTransform;
        root.Add(second);
        new Animation
        {
            Duration = TimeSpan.FromSeconds(1),
            KeyFrames =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter("TranslateY", 0.0) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter("TranslateY", 32.0) } }
            }
        }.Apply(secondTransform);

        new Animation
        {
            Duration = TimeSpan.FromSeconds(1),
            KeyFrames =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter("TranslateX", 0.0) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter("TranslateX", 32.0) } }
            }
        }.Apply(transform);
        TreeLoop.Compositor.StartPending();

        Assert.That(drawing.RenderFrame(root), Is.True);
        Assert.That(other.RenderFrame(elsewhere), Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(other.Cache.IsReadLive(moving), Is.False, "another window's owner was read live");
            Assert.That(Held(other.Cache, "_compositedFallback"), Is.Zero, "...and kept to be moved");
            Assert.That(Held(drawing.Cache, "_compositedFallback"), Is.EqualTo(2), "its own window still moves both");
        });
    }

    // The compositor plays every window's fades. A cache that never drew the owner neither reads it live nor gives it a
    // slot; and the drawing cache, once the owner's parent collapses, does not read the hidden chain live either. Two
    // fades, so the animations are sorted as well - the sort used to read them first.
    [Test]
    public void AFade_IsReadLiveNeitherByAnotherWindow_NorUnderACollapsedParent()
    {
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var drawing = new OffscreenTestRenderer(_device, factory, 64, 64);
        using var other = new OffscreenTestRenderer(_device, factory, 64, 64);

        var root = new TestRoot(64, 64);
        var page = new TestControl();
        page.Bounds = new Rect(0, 0, 64, 64);
        page.RenderSize = new Size<double>(64, 64);
        var fading = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 16, 16)) };
        fading.Bounds = new Rect(24, 24, 16, 16);
        fading.RenderSize = new Size<double>(16, 16);
        page.Add(fading);
        var steady = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 8, 8)) };
        steady.Bounds = new Rect(0, 0, 8, 8);
        steady.RenderSize = new Size<double>(8, 8);
        root.Add(page);
        root.Add(steady);
        var elsewhere = new TestRoot(64, 64);
        elsewhere.Add(new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Blue, new Rect(0, 0, 8, 8)) });

        foreach (var target in new[] { fading, steady })
        {
            new Animation
            {
                Duration = TimeSpan.FromSeconds(1),
                IterationCount = double.PositiveInfinity,
                KeyFrames =
                {
                    new KeyFrame { Cue = new Cue(0), Setters = { new Setter("Opacity", 1.0) } },
                    new KeyFrame { Cue = new Cue(1), Setters = { new Setter("Opacity", 0.2) } }
                }
            }.Apply(target);
        }

        TreeLoop.Compositor.StartPending();

        Assert.That(drawing.RenderFrame(root), Is.True);
        Assert.That(other.RenderFrame(elsewhere), Is.True);
        page.Visibility = Visibility.Collapsed;
        Assert.That(drawing.RenderFrame(root), Is.True);
        Assert.That(drawing.RenderFrame(root), Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(other.Cache.IsReadLive(fading), Is.False, "another window's fading owner was read live");
            Assert.That(other.Cache.IsReadLive(steady), Is.False);
            Assert.That(Held(other.Cache, "_fadeOwners"), Is.Zero, "...and given a fade slot");
            Assert.That(drawing.Cache.IsReadLive(page), Is.False, "the collapsed parent was read off the interface thread");
            Assert.That(drawing.Cache.IsReadLive(fading), Is.False);
        });
    }

    [Test]
    public void AChildRaisedWhileItsParentIsHidden_IsOnTopOnceShown()
    {
        TreeLoop.Animations.Reset();
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.Navy };

        var root = new TestRoot(64, 64);
        var page = new TestControl();
        page.Bounds = new Rect(0, 0, 64, 64);
        page.RenderSize = new Size<double>(64, 64);
        var red = Square(Brushes.Red, 24);
        var green = Square(Brushes.Lime, 24);
        page.Add(red);
        page.Add(green);
        root.Add(page);
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();

        page.Visibility = Visibility.Hidden;
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();
        red.ZIndex = 1;
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();
        page.Visibility = Visibility.Visible;
        Assert.That(renderer.RenderFrame(root), Is.True);

        Assert.That(RedAt(renderer, (32, 32), (32, 32)).A, Is.EqualTo(255), "the raised child is drawn over its sibling");
    }

    [Test]
    public void AChildMovedUnderAHiddenParent_TakesItsPlaceThereOnceShown()
    {
        TreeLoop.Animations.Reset();
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.Navy };

        // In paint order: the page, a green cover, then a holder; the red square moves from the holder into the page,
        // which puts it under the cover.
        var root = new TestRoot(64, 64);
        var page = Square(null, 0, 64);
        var cover = Square(Brushes.Lime, 24);
        var holder = Square(null, 0, 64);
        var red = Square(Brushes.Red, 24);
        holder.Add(red);
        root.Add(page);
        root.Add(cover);
        root.Add(holder);
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();
        Assert.That(RedAt(renderer, (32, 32), (32, 32)).A, Is.EqualTo(255), "the red square starts over the cover");

        page.Visibility = Visibility.Hidden;
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();
        holder.Remove(red);
        page.Add(red);
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();
        Assert.That(RedAt(renderer, (32, 32), (32, 32)).A, Is.Zero, "moved into the hidden page, it is not drawn");

        page.Visibility = Visibility.Visible;
        Assert.That(renderer.RenderFrame(root), Is.True);
        Assert.That(RedAt(renderer, (32, 32), (32, 32)).A, Is.Zero, "shown, it is under the cover");
    }

    // A strip, a page and a holder with a red square in it. Each child added to the strip halves the rank gap before the
    // page (hidden, it is no anchor) and the holder, so the 32nd since the last full walk finds no room: a renumber.
    private (OffscreenTestRenderer Renderer, TestRoot Root, TestControl Strip, TestControl Page, TestControl Holder,
        TestControl Red) RenumberStand()
    {
        TreeLoop.Animations.Reset();
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.Navy };

        var root = new TestRoot(64, 64);
        var strip = Square(null, 0, 64);
        var page = Square(null, 0, 64);
        var holder = Square(null, 0, 64);
        var red = Square(Brushes.Red, 24);
        holder.Add(red);
        root.Add(strip);
        root.Add(page);
        root.Add(holder);
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();

        page.Visibility = Visibility.Hidden;
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();
        return (renderer, root, strip, page, holder, red);
    }

    private static void Grow(OffscreenTestRenderer renderer, TestRoot root, TestControl strip)
    {
        strip.Add(Square(null, 0, 1));
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();
    }

    [Test]
    public void MovedUnderAHiddenParentInTheFrameThatRenumbers_IsNotDrawn()
    {
        var (renderer, root, strip, page, holder, red) = RenumberStand();
        using var _ = renderer;
        for (var i = 0; i < 31; i++) Grow(renderer, root, strip);
        Assert.That(RedAt(renderer, (32, 32), (32, 32)).A, Is.EqualTo(255), "still in the holder");

        holder.Remove(red);
        page.Add(red);
        Grow(renderer, root, strip);
        Assert.That(RedAt(renderer, (32, 32), (32, 32)).A, Is.Zero, "moved under the hidden page in the renumber frame");

        Assert.That(renderer.RenderFrame(root), Is.True);
        Assert.That(RedAt(renderer, (32, 32), (32, 32)).A, Is.Zero, "...and in the frame after");
    }

    [Test]
    public void ARenumberWhileItWaitsUnderAHiddenParent_DoesNotDrawIt()
    {
        var (renderer, root, strip, page, holder, red) = RenumberStand();
        using var _ = renderer;
        holder.Remove(red);
        page.Add(red);
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();

        for (var i = 0; i < 40; i++)
        {
            Grow(renderer, root, strip);
            Assert.That(RedAt(renderer, (32, 32), (32, 32)).A, Is.Zero, $"child {i} added to the strip");
        }
    }

    private static TestControl Square(Brush brush, int at, int size = 16)
    {
        var square = new TestControl();
        if (brush != null) square.RenderAction = s => s.DrawRectangle(brush, new Rect(0, 0, size, size));
        square.Bounds = new Rect(at, at, size, size);
        square.RenderSize = new Size<double>(size, size);
        return square;
    }

    private static (int A, int B) RedAt(OffscreenTestRenderer renderer, (int X, int Y) a, (int X, int Y) b)
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"comp_{Guid.NewGuid():N}.png");
        renderer.Save(path, ImageFileType.Png);
        try
        {
            var px = Image.Load(path).GetPixelBuffer(0, 0);
            return ((int)(px.GetPixel<uint>(a.X, a.Y) & 0xFF), (int)(px.GetPixel<uint>(b.X, b.Y) & 0xFF));
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    // A loading garland: one card drawn three times, each copy a second behind the one before it, fading 0.1 -> 0.9 over
    // four seconds, endlessly.
    private (OffscreenTestRenderer Renderer, TestRoot Root, Compositor.Entry Fade) Garland(bool endless = true)
    {
        TreeLoop.Animations.Reset();   // the heartbeat is shared with every fixture that ran before
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        var renderer = new OffscreenTestRenderer(_device, factory, 64, 64) { ClearColor = Colors.Black };

        var root = new TestRoot(64, 64);
        var card = new TestControl { RenderCloneStagger = TimeSpan.FromSeconds(1) };
        card.Bounds = new Rect(0, 24, 16, 16);
        card.RenderSize = new Size<double>(16, 16);
        var fill = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 16, 16)) };
        fill.Bounds = new Rect(0, 0, 16, 16);
        fill.RenderSize = new Size<double>(16, 16);
        card.Add(fill);
        card.RenderClones = [Matrix4x4.CreateTranslation<float>(0, 0, 0), Matrix4x4.CreateTranslation<float>(24, 0, 0), Matrix4x4.CreateTranslation<float>(48, 0, 0)];
        root.Add(card);

        fill.BeginAnimation(Adamantium.UI.Core.Controls.UIComponent.OpacityProperty,
            new DoubleAnimation
            {
                From = 0.1, To = 0.9, Duration = TimeSpan.FromSeconds(4), IterationCount = endless ? double.PositiveInfinity : 1
            });
        var entry = TreeLoop.Compositor.EntryFor(fill);
        Assert.That(entry?.Channel, Is.EqualTo(CompositorChannel.Opacity));
        TreeLoop.Compositor.StartPending();

        Assert.That(renderer.RenderFrame(root), Is.True);   // the fade's slots are made here...
        TreeLoop.MarksOf(root).Clear();
        Assert.That(renderer.RenderFrame(root), Is.True);   // ...and drawn by from here on
        TreeLoop.MarksOf(root).Clear();
        return (renderer, root, entry);
    }

    [Test]
    public void EachCopyFadesItsStaggerBehindTheOneBefore()
    {
        var (renderer, root, entry) = Garland();
        using var _ = renderer;
        while (entry.Elapsed < 2.5) Thread.Sleep(5);
        Assert.That(renderer.RenderFrame(root), Is.True);

        var (first, second, third) = Copies(renderer);
        Assert.That(first, Is.GreaterThan(second + 20), "the first copy is a second ahead of the second");
        Assert.That(second, Is.GreaterThan(third + 20), "and the second a second ahead of the third");
    }

    [Test]
    public void AGarlandThatGrows_RunsItsNewCopiesBehindLikeTheRest()
    {
        // A garland that GROWS after it settled (a list scrolled onto more pending slots), by a thousand copies: each new
        // one takes the slot of its phase and runs its stagger behind, like the ones that were there.
        TreeLoop.Animations.Reset();
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 128, 128) { ClearColor = Colors.Black };

        var root = new TestRoot(128, 128);
        var card = new TestControl { RenderCloneStagger = TimeSpan.FromMilliseconds(2) };
        card.Bounds = new Rect(0, 0, 2, 2);
        card.RenderSize = new Size<double>(2, 2);
        var fill = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 2, 2)) };
        fill.Bounds = new Rect(0, 0, 2, 2);
        fill.RenderSize = new Size<double>(2, 2);
        card.Add(fill);
        root.Add(card);

        static Matrix4x4F[] Cells(int count)
        {
            var cells = new Matrix4x4F[count];
            for (var i = 0; i < count; i++)
            {
                cells[i] = Matrix4x4.CreateTranslation<float>(i % 64 * 2, i / 64 * 2, 0);   // copy i in the 2 px cell (i % 64, i / 64)
            }

            return cells;
        }

        void Settle()
        {
            for (var frame = 0; frame < 8; frame++)
            {
                Assert.That(renderer.RenderFrame(root), Is.True);
                TreeLoop.MarksOf(root).Clear();
                if (renderer.Cache.LastDrawPath == DrawPath.Replay)
                {
                    return;   // from here on nothing walks again by itself
                }
            }
        }

        card.RenderClones = Cells(300);
        fill.BeginAnimation(Adamantium.UI.Core.Controls.UIComponent.OpacityProperty,
            new DoubleAnimation
            {
                From = 0.1, To = 0.9, Duration = TimeSpan.FromSeconds(4), IterationCount = double.PositiveInfinity
            });
        var entry = TreeLoop.Compositor.EntryFor(fill);
        TreeLoop.Compositor.StartPending();
        Settle();

        card.RenderClones = Cells(1300);
        card.InvalidateRender(false);
        RenderDirty.MarkGeometry(card);
        Settle();

        while (entry.Elapsed < 2.5) Thread.Sleep(5);
        Assert.That(renderer.RenderFrame(root), Is.True);

        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"comp_{Guid.NewGuid():N}.png");
        renderer.Save(path, ImageFileType.Png);
        try
        {
            var px = Image.Load(path).GetPixelBuffer(0, 0);
            static int Red(uint pixel) => (int)(pixel & 0xFF);
            var first = Red(px.GetPixel<uint>(0, 0));                     // copy 0
            var grown = Red(px.GetPixel<uint>(1000 % 64 * 2, 1000 / 64 * 2)); // copy 1000, two seconds behind
            Assert.That(first, Is.GreaterThan(grown + 20), "a copy the garland grew into runs behind like the rest");
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    [Test]
    public void ALoopTickDuringTheFade_LeavesTheFrameToReplay()
    {
        // The loop mirrors the value into the property every tick. While the render thread draws the fade that write must
        // not mark the element: a cloned group cannot be patched, so each mark would cost the frame a walk.
        var (renderer, root, _) = Garland();
        using var __ = renderer;

        TreeLoop.Animations.Tick(0.0);
        Assert.That(renderer.RenderFrame(root), Is.True);

        Assert.That(renderer.Cache.LastDrawPath, Is.EqualTo(DrawPath.Replay),
            "a mirrored opacity must leave the frame clean - no patch of every copy, no walk");
    }

    [Test]
    public void OnceTheGarlandStops_EveryCopyShowsTheSame()
    {
        var (renderer, root, entry) = Garland();
        using var _ = renderer;
        while (entry.Elapsed < 2.5) Thread.Sleep(5);
        Assert.That(renderer.RenderFrame(root), Is.True);
        var (early, _, late) = Copies(renderer);
        Assert.That(early, Is.GreaterThan(late + 20), "mid-pulse the copies stand apart");

        TreeLoop.Animations.Cancel(entry.Target);
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();
        Assert.That(renderer.RenderFrame(root), Is.True);

        var (first, second, third) = Copies(renderer);
        Assert.That(second, Is.EqualTo(first).Within(3), "the copies behind must not stay where the pulse left them");
        Assert.That(third, Is.EqualTo(first).Within(3));
    }

    [Test]
    public void AFiniteFade_PlaysOnEveryCopyTogether()
    {
        // Only a cycle folds the copies into a few phases; a fade that ends would need a slot per copy, so it is not
        // staggered at all.
        var (renderer, root, entry) = Garland(endless: false);
        using var _ = renderer;
        while (entry.Elapsed < 2.5) Thread.Sleep(5);
        Assert.That(renderer.RenderFrame(root), Is.True);

        var (first, second, third) = Copies(renderer);
        Assert.That(first, Is.GreaterThan(60), "the fade is under way");
        Assert.That(second, Is.EqualTo(first).Within(3));
        Assert.That(third, Is.EqualTo(first).Within(3));
    }

    [TestCase(0)]
    [TestCase(80)]
    public void HeldSkeletonCards_PulseOnScreen(int staggerMs)
    {
        // The sandbox's Skeletons stand, end to end: a held list draws one card at every slot, the card's fill pulses,
        // and every copy on screen pulses with it.
        TreeLoop.Animations.Reset();
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 200, 120) { ClearColor = Colors.Black };

        var root = new TestRoot(200, 120);
        var list = new Adamantium.UI.Controls.ItemsControl
        {
            ItemSkeletonTemplate = new Adamantium.UI.Core.Templates.DataTemplate(() =>
            {
                var card = new Adamantium.UI.Controls.Panels.Grid { RenderCloneStagger = TimeSpan.FromMilliseconds(staggerMs) };
                card.Children.Add(new Adamantium.UI.Controls.Decorators.Border { Background = Brushes.Red });
                return new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = card };
            }),
            ItemsSource = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Range(0, 500)),
            ItemsPanel = new Adamantium.UI.Controls.ItemsPanelTemplate(() => new Adamantium.UI.Core.Templates.TemplateResult
            {
                RootComponent = new Adamantium.UI.Controls.Panels.WrapPanel { ItemWidth = 24, ItemHeight = 24, HoldSkeletons = true }
            }),
            Template = new Adamantium.UI.Core.Templates.ControlTemplate(() =>
            {
                var presenter = new Adamantium.UI.Controls.ItemsPresenter();
                var result = new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = presenter };
                result.RegisterName("PART_ItemsPresenter", presenter);
                return result;
            })
        };
        root.Add(list);
        list.Measure(new Size<double>(200, 120));
        list.Arrange(new Rect(0, 0, 200, 120));
        LayoutManager.GetOrCreate(list).ExecuteLayoutPass();

        var card = System.Linq.Enumerable.Single(
            System.Linq.Enumerable.OfType<Adamantium.UI.Controls.Panels.Grid>(((IUIComponent)list.ItemsHostPanel).VisualChildren));
        var fill = card.Children[0];
        new PulseAnimation { Property = "Opacity", Min = 0.1, Max = 0.9, Duration = TimeSpan.FromSeconds(1) }
            .Apply((AdamantiumComponent)fill);
        var entry = TreeLoop.Compositor.EntryFor((AdamantiumComponent)fill, CompositorChannel.Opacity);
        Assert.That(entry, Is.Not.Null, "the fill's pulse is composited");
        TreeLoop.Compositor.StartPending();

        int RedOfTheSixthCard()
        {
            Assert.That(renderer.RenderFrame(root), Is.True);
            TreeLoop.MarksOf(root).Clear();
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"comp_{Guid.NewGuid():N}.png");
            renderer.Save(path, ImageFileType.Png);
            try
            {
                return (int)(Image.Load(path).GetPixelBuffer(0, 0).GetPixel<uint>(5 * 24 + 12, 12) & 0xFF);
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }

        RedOfTheSixthCard();
        var low = int.MaxValue;
        var high = int.MinValue;
        var until = entry.Elapsed + 2.2;
        while (entry.Elapsed < until)
        {
            var red = RedOfTheSixthCard();
            low = Math.Min(low, red);
            high = Math.Max(high, red);
            Thread.Sleep(100);
        }

        Assert.That(high - low, Is.GreaterThan(100), $"over a whole cycle the copy pulses on screen (low {low}, high {high})");
    }

    private static (int First, int Second, int Third) Copies(OffscreenTestRenderer renderer)
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"comp_{Guid.NewGuid():N}.png");
        renderer.Save(path, ImageFileType.Png);
        try
        {
            var px = Image.Load(path).GetPixelBuffer(0, 0);
            static int Red(uint pixel) => (int)(pixel & 0xFF);
            return (Red(px.GetPixel<uint>(8, 32)), Red(px.GetPixel<uint>(32, 32)), Red(px.GetPixel<uint>(56, 32)));
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    private static uint Center(OffscreenTestRenderer renderer)
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"comp_{Guid.NewGuid():N}.png");
        renderer.Save(path, ImageFileType.Png);
        try { return Image.Load(path).GetPixelBuffer(0, 0).GetPixel<uint>(32, 32); }
        finally { System.IO.File.Delete(path); }
    }

    private static (uint LeftOfCenter, uint AboveCenter) Probe(OffscreenTestRenderer renderer, out uint background)
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"comp_{Guid.NewGuid():N}.png");
        renderer.Save(path, ImageFileType.Png);
        try
        {
            var px = Image.Load(path).GetPixelBuffer(0, 0);
            background = px.GetPixel<uint>(2, 2);
            return (px.GetPixel<uint>(22, 32), px.GetPixel<uint>(32, 22));
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    // Two probe points: inside the square's starting place, and where it should be once it has slid.
    private static (uint Left, uint Right) Sample(OffscreenTestRenderer renderer, out uint background)
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"comp_{Guid.NewGuid():N}.png");
        renderer.Save(path, ImageFileType.Png);
        try
        {
            var px = Image.Load(path).GetPixelBuffer(0, 0);
            background = px.GetPixel<uint>(2, 2);
            return (px.GetPixel<uint>(8, 32), px.GetPixel<uint>(20, 32));
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    // The unit factory needs one, but nothing in this test draws a texture or text.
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
