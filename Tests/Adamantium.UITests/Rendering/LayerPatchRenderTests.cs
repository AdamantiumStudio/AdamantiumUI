using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Diagnostics;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

// A control whose unit count changes is patched into its own paint position; frames must equal a full walk AND still
// take the patch path.
[TestFixture]
[Category("Gpu")]
public class LayerPatchRenderTests
{
    private const int Dim = 128;
    private const int Rows = 6;
    private const int RowHeight = 16;

    private sealed class Scene : IDisposable
    {
        public OffscreenTestRenderer Renderer;
        public VisualRoot Root;
        public TestControl[] Backdrops;   // one per row, drawing nothing until it is given something to draw

        public void Draw()
        {
            Assert.That(Renderer.RenderFrame(Root), Is.True, "off-screen frame must render");
            TreeLoop.MarksOf(Root).Clear();
        }

        public void Dispose() => Renderer.Dispose();
    }

    private static TestControl Placed(Rect bounds)
    {
        var c = new TestControl { Bounds = bounds, RenderSize = new Size<double>(bounds.Width, bounds.Height) };
        return c;
    }

    // Rows of painted bars, each with an EMPTY sibling in front of it - the "hover backdrop": it draws nothing until it is
    // given a command, so giving it one is the 0 -> 1 unit-count change this whole path exists for. Built from visual
    // children with explicit bounds rather than a panel, so the test states exactly one thing: what the cache does with a
    // control that starts drawing.
    private static Scene NewScene(bool withInstancedGeometry = false, bool withText = false)
    {
        FrameTrace.Enabled = true;   // so a refusal names itself in the failure message
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new StubResourceFactory());
        var renderer = new OffscreenTestRenderer(device, factory, Dim, Dim) { ClearColor = Colors.Black };

        var stage = Placed(new Rect(0, 0, Dim, Dim));
        var backdrops = new TestControl[Rows];
        for (var i = 0; i < Rows; i++)
        {
            var y = i * RowHeight;
            backdrops[i] = Placed(new Rect(0, y, Dim, RowHeight));
            stage.Add(backdrops[i]);                              // behind: this is what materializes

            var bar = Placed(new Rect(0, y + 4, 100, 8));
            bar.RenderAction = s => s.DrawRectangle(Brushes.Blue, new Rect(0, 0, 100, 8));
            stage.Add(bar);                                       // in front: what the backdrop must stay under
        }

        // Arbitrary geometry sharing one mesh = the instanced-fill path, which puts a flush op in the recorded stream.
        // A backdrop appearing must never end up drawn on the far side of it.
        if (withInstancedGeometry)
        {
            var shapes = Placed(new Rect(0, Rows * RowHeight, Dim, 24));
            shapes.RenderAction = s => s
                .DrawGeometry(Brushes.Green, new RectangleGeometry(new Rect(2, 2, 20, 20)))
                .DrawGeometry(Brushes.Green, new RectangleGeometry(new Rect(30, 2, 20, 20)));
            stage.Add(shapes);
        }

        var scene = new Scene { Renderer = renderer, Root = new VisualRoot(stage, Dim, Dim), Backdrops = backdrops };
        scene.Draw();
        return scene;
    }

    private static void Show(TestControl backdrop, Brush brush)
    {
        backdrop.RenderAction = brush == null
            ? null
            : s => s.DrawRectangle(brush, new Rect(0, 0, Dim, RowHeight));
        backdrop.Invalidate();
    }

    private static byte[] Pixels(OffscreenTestRenderer renderer)
    {
        using var img = renderer.RenderTarget.ResolveTexture.ToImage();
        var bytes = new byte[(int)img.TotalSizeInBytes];
        Marshal.Copy(img.DataPointer, bytes, 0, bytes.Length);
        return bytes;
    }

    private static int DifferingPixels(byte[] a, byte[] b)
    {
        var count = 0;
        for (var i = 0; i < a.Length; i += 4)
        {
            if (a[i] != b[i] || a[i + 1] != b[i + 1] || a[i + 2] != b[i + 2] || a[i + 3] != b[i + 3]) count++;
        }

        return count;
    }

    // The reference: the SAME scene drawn by a full WALK, which orders everything by construction. Taken from the same
    // harness - a second renderer means a second render target, and the device runs out of BAR memory once a few fixtures
    // do that.
    private static void AssertMatchesAFullWalk(Scene scene, byte[] patched, string because)
    {
        TreeLoop.MarksOf(scene.Root).MarkStructural();
        scene.Draw();

        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.False, "the reference frame has to actually walk");
        Assert.That(DifferingPixels(patched, Pixels(scene.Renderer)), Is.Zero, because);
    }

    // A frame with no changes replays the recorded op stream instead of walking (needs a device for the replay branch).
    [Test]
    public void AnIdleFrame_Replays_InsteadOfWalkingTheSceneAgain()
    {
        using var scene = NewScene();

        Show(scene.Backdrops[2], Brushes.Red);
        scene.Draw();                       // settle: this frame legitimately patches
        var settled = Pixels(scene.Renderer);

        for (var frame = 0; frame < 3; frame++)
        {
            scene.Draw();                   // nothing touched between draws

            Assert.Multiple(() =>
            {
                Assert.That(scene.Renderer.Cache.LastBuildKind, Is.EqualTo(RenderBuildKind.Clean),
                    $"idle frame {frame}: nothing changed, so the build has to classify as Clean");
                Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True,
                    $"idle frame {frame}: a clean frame must replay the recorded ops, not walk the scene again");
            });
        }

        // A replay that draws something else is worse than a walk, so the picture is checked too - the flag alone would
        // pass just as happily on an op stream that lost half its draws.
        Assert.That(DifferingPixels(settled, Pixels(scene.Renderer)), Is.Zero,
            "three replayed idle frames must be pixel-identical to the frame they replay");
    }

    [Test]
    public void ABackdropAppearing_IsPatched_AndMatchesAFullWalk()
    {
        using var scene = NewScene();

        Show(scene.Backdrops[2], Brushes.Red);
        scene.Draw();

        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True,
            "a control that starts drawing must be patched into place, not cost the scene a walk");
        AssertMatchesAFullWalk(scene, Pixels(scene.Renderer),
            "the patched frame must be pixel-identical to the same scene drawn by a full walk");
    }

    [Test]
    public void ABackdropAppearing_StaysUnderItsRow_NotOverIt()
    {
        // The placement itself: the newcomer's paint rank puts it BEHIND the bar of its row. Borrowing a neighbor's place
        // instead of using its own rank is how a selection ended up on top of the thing it was meant to sit behind.
        using var scene = NewScene();

        Show(scene.Backdrops[3], Brushes.Red);
        scene.Draw();

        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True, "the patch must be taken for this frame");
        AssertMatchesAFullWalk(scene, Pixels(scene.Renderer), "the backdrop must sit under its row, exactly as a walk puts it");
    }

    [Test]
    public void ABackdropAppearing_NeverDrawsOverInstancedGeometry()
    {
        // NEGATIVE: an instanced flush is a real barrier in the op stream. Whether the frame patches or walks is the
        // cache's business - the picture is not allowed to differ either way.
        using var scene = NewScene(withInstancedGeometry: true);

        Show(scene.Backdrops[3], Brushes.Red);
        scene.Draw();

        AssertMatchesAFullWalk(scene, Pixels(scene.Renderer),
            "a backdrop appearing in a frame that also draws instanced geometry must land where a walk puts it");
    }

    [Test]
    public void InstancedGeometryElsewhere_DoesNotCostTheFrameItsPatch()
    {
        // THE INVARIANT, stated as a test: geometry that has nothing to do with this control must not change what this
        // control costs. This is the one that fails the moment somebody reintroduces a frame-wide "does this frame
        // contain X" flag - which is exactly how every hover in a window came to cost a full walk of the scene.
        using var scene = NewScene(withInstancedGeometry: true);

        Show(scene.Backdrops[1], Brushes.Red);
        scene.Draw();

        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True,
            "instanced geometry elsewhere in the frame must not decide whether THIS control can be patched");
    }

    [Test]
    public void RepeatedAppearAndVanish_KeepsPatching_AndDoesNotExhaustTheArena()
    {
        // NEGATIVE, and about the PATH rather than the picture: the arena used to fill with blocks one item too small to
        // reuse, so after a couple of moves every frame silently fell back to the full walk - the pixels stayed perfect
        // and the frame rate collapsed. A picture test cannot see that; this one can.
        using var scene = NewScene();

        for (var i = 0; i < 12; i++)
        {
            Show(scene.Backdrops[i % Rows], Brushes.Red);
            scene.Draw();
            Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True, $"appearing backdrop {i} must patch, not walk");

            Show(scene.Backdrops[i % Rows], null);
            scene.Draw();
            Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True,
                $"vanishing backdrop {i} must patch, not walk (frame was {scene.Renderer.Cache.LastBuildKind}, gate {scene.Renderer.Cache.LastWalkReason}, refused by {FrameTrace.Refuser})");
        }

        AssertMatchesAFullWalk(scene, Pixels(scene.Renderer), "and after all that the scene must still be drawn correctly");
    }

    // A stroke is one record a point: the wire a node graph let go of stayed on screen, all but its last point.
    [Test]
    public void AnInkStrokeVanishing_LeavesNoneOfItsPoints()
    {
        using var scene = NewScene();
        var ink = new InkBrush
        {
            Points = [new Vector2F(4, 4), new Vector2F(40, 12), new Vector2F(80, 4), new Vector2F(120, 12)],
            Count = 4,
            Color = Colors.White,
            Thickness = 3
        };
        var empty = Pixels(scene.Renderer);

        Show(scene.Backdrops[2], ink);
        scene.Draw();
        Assert.That(DifferingPixels(empty, Pixels(scene.Renderer)), Is.GreaterThan(50), "the stroke is drawn");

        Show(scene.Backdrops[2], null);
        scene.Draw();

        Assert.Multiple(() =>
        {
            Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True, "a vanishing stroke is patched, not walked");
            Assert.That(DifferingPixels(empty, Pixels(scene.Renderer)), Is.Zero, "nothing of the stroke is left");
        });
    }

    // A layer of rectangles spans the ranks up to what ended it; one of an ellipse is known by that end alone, so what
    // lies between belongs to neither layer. So stands a list's badge with its arrows after the value.
    [TestCase(false, 60)]
    [TestCase(false, 20)]
    [TestCase(true, 60)]
    public void ControlsAppearingBetweenTwoCutOnes_AreDrawnInTheirOwnOrder(bool ellipse, double left)
    {
        FrameTrace.Enabled = true;
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new StubResourceFactory());
        var stage = Placed(new Rect(0, 0, Dim, Dim));
        var cut = Placed(new Rect(0, 0, 40, 40));
        cut.ClipToBounds = true;
        cut.RenderAction = s => _ = ellipse
            ? s.DrawEllipse(new Rect(0, 0, 40, 40), Brushes.Blue, 0, 360, EllipseType.Sector)
            : s.DrawRectangle(Brushes.Blue, new Rect(0, 0, 40, 40));
        stage.Add(cut);
        var stacked = new[] { Placed(new Rect(left, 0, 40, 40)), Placed(new Rect(left + 4, 4, 32, 32)), Placed(new Rect(left + 8, 8, 24, 24)) };
        foreach (var each in stacked) stage.Add(each);
        var last = Placed(new Rect(0, 60, 40, 40));
        last.ClipToBounds = true;
        last.RenderAction = s => s.DrawRectangle(Brushes.Blue, new Rect(0, 0, 40, 40));
        stage.Add(last);
        using var scene = new Scene
        {
            Renderer = new OffscreenTestRenderer(device, factory, Dim, Dim) { ClearColor = Colors.Black },
            Root = new VisualRoot(stage, Dim, Dim),
            Backdrops = stacked
        };
        scene.Draw();

        var brushes = new[] { Brushes.Red, Brushes.White, Brushes.Green };
        for (var i = 0; i < stacked.Length; i++)
        {
            var (brush, size) = (brushes[i], stacked[i].RenderSize);
            stacked[i].RenderAction = s => s.DrawRectangle(brush, new Rect(0, 0, size.Width, size.Height));
            stacked[i].Invalidate();
        }

        scene.Draw();

        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True, $"patched, not walked: {FrameTrace.Refuser}");
        Assert.That(scene.Renderer.Cache.LayersDescribeTheStream(out var why), Is.True, why);
        AssertMatchesAFullWalk(scene, Pixels(scene.Renderer), "each of the three is drawn over the one before it");
    }

    private sealed class StubResourceFactory : IResourceFactory
    {
        public uint MaxTextureDimension => uint.MaxValue;
        public uint MaxTextureArrayLayers => uint.MaxValue;

        public ITexture CreateTexture(TextureDescription description, byte[] pixelData) => throw new NotSupportedException();
        public ITexture CreateTextureArray(TextureDescription description, IReadOnlyList<byte[]> layers) => throw new NotSupportedException();
        public ITexture ImportSharedSurface(SharedSurfaceDescriptor descriptor) => throw new NotSupportedException();
        public IRenderTarget CreateRenderTarget(uint width, uint height, MSAALevel msaa, SurfaceFormat format, TextureLayout desiredLayout) => throw new NotSupportedException();
        public FontRenderer GetFontRenderer(IGraphicsDevice graphicsDevice) => throw new NotSupportedException();
    }
}
