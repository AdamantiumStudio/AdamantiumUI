using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Rendering;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

// A re-rendered text block is patched into its own glyph slots instead of walking; patched frames must equal a full walk,
// and negative tests state what must not be patched.
[TestFixture]
[Category("Gpu")]
public class TextPatchRenderTests
{
    private const int Dim = 128;

    // Text is the one render path that needs a real FontRenderer, so the other fixtures' throwing stub won't do.
    private sealed class FontResourceFactory : IResourceFactory
    {
        public uint MaxTextureDimension => uint.MaxValue;
        public uint MaxTextureArrayLayers => uint.MaxValue;

        private readonly Dictionary<IGraphicsDevice, FontRenderer> _renderers = new();

        public ITexture CreateTexture(TextureDescription description, byte[] pixelData) => throw new NotSupportedException();
        public ITexture CreateTextureArray(TextureDescription description, IReadOnlyList<byte[]> layers) => throw new NotSupportedException();
        public ITexture ImportSharedSurface(SharedSurfaceDescriptor descriptor) => throw new NotSupportedException();
        public IRenderTarget CreateRenderTarget(uint width, uint height, MSAALevel msaa, SurfaceFormat format, TextureLayout desiredLayout) => throw new NotSupportedException();

        public FontRenderer GetFontRenderer(IGraphicsDevice graphicsDevice)
        {
            if (!_renderers.TryGetValue(graphicsDevice, out var renderer))
            {
                _renderers[graphicsDevice] = renderer = new FontRenderer(graphicsDevice);
            }

            return renderer;
        }
    }

    private sealed class Scene : IDisposable
    {
        public OffscreenTestRenderer Renderer;
        public VisualRoot Root;
        public TextBlock[] Blocks;

        public void Draw()
        {
            ((IMeasurableComponent)Root).Measure(new Size<double>(Dim, Dim));
            ((IMeasurableComponent)Root).Arrange(new Rect(0, 0, Dim, Dim));
            Assert.That(Renderer.RenderFrame(Root), Is.True, "off-screen frame must render");
            TreeLoop.MarksOf(Root).Clear();   // no UIApplication here: the harness clears what the app normally clears per frame
        }

        public void Dispose() => Renderer.Dispose();
    }

    private static Scene NewScene(params string[] texts)
    {
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new FontResourceFactory());
        var renderer = new OffscreenTestRenderer(device, factory, Dim, Dim) { ClearColor = Colors.Black };

        var stack = new StackPanel { Orientation = Orientation.Vertical };
        var blocks = new TextBlock[texts.Length];
        for (var i = 0; i < texts.Length; i++)
        {
            blocks[i] = new TextBlock { Text = texts[i], Foreground = Brushes.White, FontSize = 18 };
            stack.Children.Add(blocks[i]);
        }

        var scene = new Scene { Renderer = renderer, Root = new VisualRoot(stack, Dim, Dim), Blocks = blocks };
        scene.Draw();
        return scene;
    }

    private static byte[] Pixels(OffscreenTestRenderer renderer)
    {
        using var img = renderer.RenderTarget.ResolveTexture.ToImage();
        var bytes = new byte[(int)img.TotalSizeInBytes];
        Marshal.Copy(img.DataPointer, bytes, 0, bytes.Length);
        return bytes;
    }

    // The reference: the SAME scene drawn by a full WALK. Taken from the same harness on purpose - a second
    // OffscreenTestRenderer means a second render target, and the device runs out of BAR memory once a few fixtures do
    // that. Comparing within one scene is also the stronger statement: patch and walk must agree on THIS frame.
    private static void AssertMatchesAFullWalk(Scene scene, byte[] patched, string because)
    {
        TreeLoop.MarksOf(scene.Root).MarkStructural();   // a structural build takes neither replay path - it re-records everything
        scene.Draw();

        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.False, "the reference frame has to actually walk");
        Assert.That(DifferingPixels(patched, Pixels(scene.Renderer)), Is.Zero, because);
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

    [Test]
    public void SameGlyphCount_PatchesTheRun_InsteadOfWalkingTheScene()
    {
        using var scene = NewScene("600 fps");

        scene.Blocks[0].Text = "598 fps";   // the overlay's case: the number ticks, the glyph count does not
        scene.Draw();

        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True,
            "a text block whose glyph count is unchanged must be patched in place, not cost the frame a full walk");
        AssertMatchesAFullWalk(scene, Pixels(scene.Renderer),
            "the patched frame must be pixel-identical to the same text drawn by a full walk");
    }

    [Test]
    public void PatchingOneBlock_DoesNotDisturbItsNeighbor()
    {
        // The failure this guards: a run written at the wrong offset lands in the NEXT block's glyphs. Both blocks share
        // one batch, so a neighbor is exactly what a bad offset hits - and it looks like a font bug, not a cache bug.
        using var scene = NewScene("600 fps", "layout 0.02");

        scene.Blocks[0].Text = "598 fps";
        scene.Draw();

        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True, "the patch must be taken for this frame");
        AssertMatchesAFullWalk(scene, Pixels(scene.Renderer),
            "the untouched neighbor must be drawn exactly as a full walk draws it");
    }

    // The count change with a NEIGHBOR in the same batch - which is what a diagnostics plate always has, and what an
    // app always has. Re-issuing a run means everything after it in that segment shifts, so this is where an offset that
    // is right for one block on its own goes wrong: the frame keeps showing the text it had, and only something that
    // forces a walk (moving the mouse) puts the new one up.
    [Test]
    public void GlyphCountChange_WithANeighbor_StillShowsTheNewText()
    {
        using var scene = NewScene("600 fps", "layout 0.02");

        scene.Blocks[0].Text = "1200 fps";
        scene.Draw();
        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True, "it must be spliced, not walked");
        AssertMatchesAFullWalk(scene, Pixels(scene.Renderer), "the longer text AND its neighbor must be what a walk draws");

        scene.Blocks[0].Text = "6 fps";
        scene.Draw();
        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True, "...and so must the shrink");
        AssertMatchesAFullWalk(scene, Pixels(scene.Renderer), "the shorter text must not leave a tail, nor move its neighbor");
    }

    // A neighbor that fills a background under some of its text draws in two arenas. The grown run carries the glyph
    // segment to the end of the batch (a walked segment has no room to spare), and a second growth shifts what follows it
    // within the room the move left; the neighbor's glyphs go with it either way, and where the cache keeps them has to
    // follow, or its next recolor rewrites glyphs that are no longer its own.
    [TestCase("1200 fps", null)]
    [TestCase("1200 fps", "12000 fps")]
    public void AGrownRun_CarriesANeighborThatAlsoFills(string grown, string grownAgain)
    {
        using var scene = NewScene("600 fps", string.Empty);
        var marked = scene.Blocks[1];
        marked.Inlines.Add(new Run { Text = "layout", Background = Brushes.Blue });
        marked.Inlines.Add(new Run { Text = " 0.02" });
        TreeLoop.MarksOf(scene.Root).MarkStructural();
        scene.Draw();

        foreach (var text in grownAgain == null ? new[] { grown } : new[] { grown, grownAgain })
        {
            scene.Blocks[0].Text = text;
            scene.Draw();
            Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True, "the grown run must be spliced, not walked");
        }

        marked.Foreground = Brushes.Red;
        scene.Draw();
        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True, "a color-only change must patch");
        AssertMatchesAFullWalk(scene, Pixels(scene.Renderer), "the neighbor's glyphs must be recolored where they are now");
    }

    // An underline is drawn after the text, so the neighbor's group is the text's and the line's rects are kept apart:
    // its glyph run still describes its text alone after the move, and a recolor patches it instead of walking the scene.
    [Test]
    public void AGrownRun_LeavesAnUnderlinedNeighborPatchable()
    {
        using var scene = NewScene("600 fps", string.Empty);
        var underlined = scene.Blocks[1];
        underlined.Inlines.Add(new Run { Text = "layout", TextDecorations = TextDecorations.Underline });
        underlined.Inlines.Add(new Run { Text = " 0.02" });
        TreeLoop.MarksOf(scene.Root).MarkStructural();
        scene.Draw();

        scene.Blocks[0].Text = "1200 fps";
        scene.Draw();
        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True, "the grown run must be spliced, not walked");

        underlined.Foreground = Brushes.Red;
        scene.Draw();
        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True, "the recolor must patch, not walk");
        AssertMatchesAFullWalk(scene, Pixels(scene.Renderer), "the neighbor's glyphs and line must be recolored where they are");
    }

    [Test]
    public void GlyphCountChange_ReIssuesTheRun_InsteadOfWalkingTheScene()
    {
        // A glyph count change re-issues the block's run inside its segment; both longer and shorter text are checked.
        using var scene = NewScene("600 fps");

        scene.Blocks[0].Text = "1200 fps";
        scene.Draw();

        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True, "a block that GREW must be re-issued, not walked");
        AssertMatchesAFullWalk(scene, Pixels(scene.Renderer), "and the patched frame must show the new, longer text");

        scene.Blocks[0].Text = "6 fps";
        scene.Draw();

        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True, "...and so must one that SHRANK");
        AssertMatchesAFullWalk(scene, Pixels(scene.Renderer), "with no tail of the longer text left behind");
    }

    // A disabled button's content fades as its text is redrawn: the fade's new slot has to reach the text the splice
    // does not re-stage - the neighbor with a color of its own drew at full alpha.
    [Test]
    public void AFadeStartedWithAReIssuedRun_ReachesTheNeighborToo()
    {
        using var scene = NewScene("600 fps", "steady");
        var panel = (Adamantium.UI.Core.Controls.UIComponent)scene.Blocks[0].VisualParent;

        panel.Opacity = 0.4;
        scene.Blocks[0].Text = "1200 fps";
        scene.Draw();

        AssertMatchesAFullWalk(scene, Pixels(scene.Renderer), "both blocks must be drawn at the panel's alpha");
    }

    // A zoomed graph: its nodes move every frame while the zoom readout beside them changes length. The text hands the
    // patch over to the splice, and a node's outlined icon - a transparent fill batched, its stroke drawn by itself - has
    // to come along: it stayed where the frame before had put it.
    [TestCase(false)]
    [TestCase(true)]
    public void AMoveWhileATextChangesLength_TakesTheStrokesDrawnApartAlong(bool motionNode)
    {
        var device = GpuTestDevice.Device;
        using var renderer = new OffscreenTestRenderer(device, new RenderUnitFactory(device, new FontResourceFactory()),
            Dim, Dim) { ClearColor = Colors.Black };

        // As wide as its longest text, as the readout's box is: only its glyphs change, never its place.
        var readout = new TextBlock { Text = "8", Foreground = Brushes.White, FontSize = 18, Width = Dim };
        var transform = new Transform();
        var node = new Adamantium.UI.Controls.Decorators.Border
        {
            Width = 40, Height = 40, RenderTransform = transform, IsRenderMotionNode = motionNode,
            Child = new Adamantium.UI.Controls.Shapes.Path
            {
                Data = Adamantium.Core.TypeParsing.TypeParser.Parse<Adamantium.UI.Core.Media.Geometry>("M0,0 L20,0 L20,20 L0,20 Z"),
                Fill = Brushes.Transparent, Stroke = Brushes.Red, StrokeThickness = 2,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
            }
        };
        var stage = new Canvas();
        stage.Children.Add(readout);
        stage.Children.Add(node);
        Canvas.SetTop(node, 40);

        var scene = new Scene { Renderer = renderer, Root = new VisualRoot(stage, Dim, Dim) };
        scene.Draw();
        scene.Draw();

        for (var step = 1; step <= 6; step++)
        {
            transform.TranslateX = step * 9;
            readout.Text = new string('8', 1 + step);
            scene.Draw();

            Assert.That(renderer.Cache.LastFrameReplayed, Is.True, $"step {step}: a move and a longer text must patch");
            AssertMatchesAFullWalk(scene, Pixels(renderer), $"step {step}: the outline must be where its node is");
        }
    }

    [Test]
    public void ColorChangeAlone_IsPatched()
    {
        // Same glyphs, different per-instance color: the whole point of baking foreground per instance. If this walks,
        // every hover/selection highlight over text costs the scene a redraw.
        using var scene = NewScene("600 fps");
        var white = Pixels(scene.Renderer);

        scene.Blocks[0].Foreground = Brushes.Red;
        scene.Draw();
        var red = Pixels(scene.Renderer);

        Assert.That(scene.Renderer.Cache.LastFrameReplayed, Is.True, "a color-only text change must patch");
        Assert.That(DifferingPixels(white, red), Is.Not.Zero,
            "the color really did change - otherwise this would pass on a frame that drew nothing");
        AssertMatchesAFullWalk(scene, red, "the recolored glyphs must match what a full walk bakes");
    }
    [Test]
    public void ZZ_ProbeGlyphSplice()
    {
        var dir = Path.Combine(Path.GetTempPath(), "AdamantiumTests") + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(dir);
        using var scene = NewScene("600 fps");
        Shot(scene, dir + "1-before.png");

        scene.Blocks[0].Text = "1200 fps";
        scene.Draw();
        Shot(scene, dir + "2-patched.png");
        TestContext.Out.WriteLine("replayed=" + scene.Renderer.Cache.LastFrameReplayed + " " + scene.Renderer.Cache.DumpGroups());

        TreeLoop.MarksOf(scene.Root).MarkStructural();
        scene.Draw();
        Shot(scene, dir + "3-walk.png");
        TestContext.Out.WriteLine("walk " + scene.Renderer.Cache.DumpGroups());
    }

    private static void Shot(Scene scene, string path)
    {
        using var img = scene.Renderer.RenderTarget.ResolveTexture.ToImage();
        img.Save(path, Adamantium.Imaging.ImageFileType.Png);
    }
}

