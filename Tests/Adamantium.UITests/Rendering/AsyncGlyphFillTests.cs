using System;
using System.Collections.Generic;
using System.Diagnostics;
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
using Adamantium.UI.Rendering.Verification;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

// Glyphs rasterize on workers and text rebuilds as they land: the final pixels match a synchronous fill, and a render
// with no next frame fills inline.
[TestFixture]
[Category("Gpu")]
public class AsyncGlyphFillTests
{
    private const int Dim = 96;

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

    private static byte[] Pixels(OffscreenTestRenderer renderer)
    {
        using var img = renderer.RenderTarget.ResolveTexture.ToImage();
        var bytes = new byte[(int)img.TotalSizeInBytes];
        Marshal.Copy(img.DataPointer, bytes, 0, bytes.Length);
        return bytes;
    }

    private static int Ink(byte[] px)
    {
        var count = 0;
        for (var i = 0; i < px.Length; i += 4)
        {
            if (px[i] > 40 || px[i + 1] > 40 || px[i + 2] > 40) count++;
        }

        return count;
    }

    // Text whose glyphs are asked for asynchronously still ends up on screen: draw frames until the workers have caught
    // up, and the result is the same ink a synchronous fill produces. The interesting half is the FIRST frame, which is
    // allowed to be short of letters - that is the whole point - so what is pinned is that it CONVERGES, not that it is
    // instant.
    [Test]
    public void TextAsked_ForAsynchronously_StillArrives()
    {
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new FontResourceFactory());
        using var renderer = new OffscreenTestRenderer(device, factory, Dim, Dim) { ClearColor = Colors.Black };

        var block = new TextBlock { Text = "Wg8", Foreground = Brushes.White, FontSize = 28 };
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.Children.Add(block);
        var root = new VisualRoot(stack, Dim, Dim);

        var wasSynchronous = FontAtlasStore.SynchronousFill;
        FontAtlasStore.SynchronousFill = false;
        try
        {
            var sw = Stopwatch.StartNew();
            var ink = 0;
            // Each frame adopts whatever the workers finished; five seconds is a ceiling for the harness, not a target.
            while (sw.Elapsed.TotalSeconds < 5)
            {
                ((IMeasurableComponent)root).Measure(new Size<double>(Dim, Dim));
                ((IMeasurableComponent)root).Arrange(new Rect(0, 0, Dim, Dim));
                Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");
                TreeLoop.MarksOf(root).MarkStructural();
                ink = Ink(Pixels(renderer));
                if (ink > 0 && !FontAtlasStore.HasPendingGlyphs) break;
            }

            TreeLoop.MarksOf(root).Clear();
            Assert.That(ink, Is.GreaterThan(0), "the letters have to appear once their glyphs have been rasterized");
        }
        finally
        {
            FontAtlasStore.SynchronousFill = wasSynchronous;
        }
    }

    private sealed class CountingTextBlock : TextBlock
    {
        public int Renders;

        protected override void OnRender(IDrawingContext context)
        {
            Renders++;
            base.OnRender(context);
        }
    }

    // Letters landing patch their text in the frame they land in: the element is not recorded again, the scene is walked
    // at most once, and every frame drawn shows every glyph the text has (the verifier counts them).
    [Test]
    public void LettersLanding_PatchTheirText_WithoutRecordingItAgain()
    {
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new FontResourceFactory());
        using var renderer = new OffscreenTestRenderer(device, factory, Dim, Dim) { ClearColor = Colors.Black };
        var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "verify-tests", Guid.NewGuid().ToString("N"));
        var settings = new FrameVerification { Folder = folder, IsEnabled = true };

        var block = new CountingTextBlock { Text = "Zk7", Foreground = Brushes.White, FontSize = 30 };
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.Children.Add(block);
        var root = new VisualRoot(stack, Dim, Dim);
        var verifier = new FrameVerifier(settings, root);
        renderer.Cache.Observer = verifier;

        var wasSynchronous = FontAtlasStore.SynchronousFill;
        FontAtlasStore.SynchronousFill = false;
        try
        {
            ((IMeasurableComponent)root).Measure(new Size<double>(Dim, Dim));
            ((IMeasurableComponent)root).Arrange(new Rect(0, 0, Dim, Dim));
            Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");
            TreeLoop.MarksOf(root).Clear();
            var renders = block.Renders;
            var walks = 0;
            var why = new List<string>();
            var traced = Adamantium.UI.Core.Diagnostics.FrameTrace.Enabled;
            Adamantium.UI.Core.Diagnostics.FrameTrace.Enabled = true;

            var sw = Stopwatch.StartNew();
            do
            {
                Adamantium.UI.Core.Diagnostics.FrameTrace.Refuser = null;
                Adamantium.UI.Core.Diagnostics.FrameTrace.LayoutChangedBy = null;
                Assert.That(renderer.RenderFrame(root), Is.True);
                TreeLoop.MarksOf(root).Clear();
                verifier.FrameDrawn(renderer.Cache);
                if (!renderer.Cache.LastFrameReplayed)
                {
                    walks++;
                    why.Add($"{renderer.Cache.LastBuildKind} {Adamantium.UI.Core.Diagnostics.FrameTrace.Refuser} " +
                            $"{Adamantium.UI.Core.Diagnostics.FrameTrace.LayoutChangedBy}");
                }
            }
            while (FontAtlasStore.HasPendingGlyphs && sw.Elapsed.TotalSeconds < 5);

            Adamantium.UI.Core.Diagnostics.FrameTrace.Enabled = traced;

            Assert.Multiple(() =>
            {
                Assert.That(Ink(Pixels(renderer)), Is.GreaterThan(0), "the letters arrive");
                Assert.That(block.Renders, Is.EqualTo(renders), "landing letters do not record the text again");
                // Once at most: a text with no letters yet draws on its own, and moving it into the batch when they come
                // is a walk - every later batch of letters is a patch.
                Assert.That(walks, Is.LessThanOrEqualTo(1), "nor walk the scene: " + string.Join("; ", why));
                Assert.That(settings.MismatchedFrames, Is.Zero, "and every frame drawn has every glyph the text has");
            });
        }
        finally
        {
            FontAtlasStore.SynchronousFill = wasSynchronous;
            settings.IsEnabled = false;
            if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
        }
    }

    // Letters landing need nobody to ask for them: frames drawn as the window draws them - nothing marked, nothing
    // nudged - take them in, and the loop of the text's instance is woken to patch what they changed.
    [Test]
    public void LettersLanding_WakeTheirInstance_AndAreDrawnWithoutANudge()
    {
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new FontResourceFactory());
        using var renderer = new OffscreenTestRenderer(device, factory, Dim, Dim) { ClearColor = Colors.Black };

        // Letters and a size no other test here asks for: the atlas is shared, and ones it holds land at once.
        var block = new TextBlock { Text = "Jq5", Foreground = Brushes.White, FontSize = 33 };
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.Children.Add(block);
        var root = new VisualRoot(stack, Dim, Dim);
        var loop = TreeLoop.Of(root);

        var wasSynchronous = FontAtlasStore.SynchronousFill;
        FontAtlasStore.SynchronousFill = false;
        try
        {
            ((IMeasurableComponent)root).Measure(new Size<double>(Dim, Dim));
            ((IMeasurableComponent)root).Arrange(new Rect(0, 0, Dim, Dim));
            Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");
            TreeLoop.MarksOf(root).Clear();
            var pendingAfterTheFirst = FontAtlasStore.HasPendingGlyphs;
            var asked = loop.FrameRequests;

            var sw = Stopwatch.StartNew();
            while (FontAtlasStore.HasPendingGlyphs && sw.Elapsed.TotalSeconds < 5)
            {
                Assert.That(renderer.RenderFrame(root), Is.True);
                TreeLoop.MarksOf(root).Clear();
            }

            Assert.Multiple(() =>
            {
                Assert.That(pendingAfterTheFirst, Is.True, "precondition: the first frame was short of letters");
                Assert.That(FontAtlasStore.HasPendingGlyphs, Is.False, "the letters landed");
                Assert.That(loop.FrameRequests, Is.GreaterThan(asked), "and woke the loop of the text's instance");
                Assert.That(Ink(Pixels(renderer)), Is.GreaterThan(0), "and are drawn");
            });
        }
        finally
        {
            FontAtlasStore.SynchronousFill = wasSynchronous;
        }
    }

    // The overlay takes in every letter after the content looked for them and before it is drawn. The layer has none in
    // that frame: its texture held as finished, it stayed without them for good.
    [Test]
    public void LettersTakenInByAnotherCache_StillReachTheirLayer()
    {
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new FontResourceFactory());
        using var renderer = new OffscreenTestRenderer(device, factory, Dim, Dim) { ClearColor = Colors.Black };

        // Letters no other test here asks for.
        var block = new TextBlock { Text = "i", Foreground = Brushes.White, FontSize = 31 };
        var layer = new StackPanel { Orientation = Orientation.Vertical, IsLayer = true, Opacity = 0.9 };
        layer.Children.Add(block);
        var root = new VisualRoot(layer, Dim, Dim);

        void Draw(int frames)
        {
            for (var frame = 0; frame < frames; frame++)
            {
                ((IMeasurableComponent)root).Measure(new Size<double>(Dim, Dim));
                ((IMeasurableComponent)root).Arrange(new Rect(0, 0, Dim, Dim));
                Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");
                TreeLoop.MarksOf(root).Clear();
            }
        }

        var wasSynchronous = FontAtlasStore.SynchronousFill;
        FontAtlasStore.SynchronousFill = false;
        try
        {
            // One letter is there before the rest: the text is drawn in a batch, patched in place as they land.
            Draw(frames: 1);
            for (var sw = Stopwatch.StartNew(); FontAtlasStore.HasPendingGlyphs && sw.Elapsed.TotalSeconds < 5;)
            {
                Draw(frames: 1);
            }

            Draw(frames: 2);
            var one = Ink(Pixels(renderer));
            block.Text = "iBv6";
            var taken = false;
            var overlay = new TestControl
            {
                Bounds = new Rect(0, 0, 1, 1),
                RenderSize = new Size<double>(1, 1),
                RenderAction = _ =>
                {
                    var sw = Stopwatch.StartNew();
                    while (FontAtlasStore.HasPendingGlyphs && sw.Elapsed.TotalSeconds < 5)
                    {
                        taken |= FontAtlasStore.PumpReadyGlyphs();
                        System.Threading.Thread.Sleep(1);
                    }
                }
            };
            renderer.Adorners = [overlay];
            Draw(frames: 3);

            Assert.Multiple(() =>
            {
                Assert.That(taken, Is.True, "precondition: another cache took the letters in");
                Assert.That(one, Is.GreaterThan(0), "precondition: the first letter shows");
                Assert.That(Ink(Pixels(renderer)), Is.GreaterThan(one * 3), "and the layer shows them all");
            });
        }
        finally
        {
            FontAtlasStore.SynchronousFill = wasSynchronous;
        }
    }

    // A one-shot render has no "next frame", so it must not hand back a picture with the text still missing: the
    // synchronous switch is what every bake path (RenderTargetBitmap, the designer preview, this test harness) turns on.
    [Test]
    public void AOneShotRender_FillsItsGlyphsInline()
    {
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new FontResourceFactory());
        using var renderer = new OffscreenTestRenderer(device, factory, Dim, Dim) { ClearColor = Colors.Black };

        var wasSynchronous = FontAtlasStore.SynchronousFill;
        FontAtlasStore.SynchronousFill = true;
        try
        {
            var block = new TextBlock { Text = "Qx4", Foreground = Brushes.White, FontSize = 28 };
            var stack = new StackPanel { Orientation = Orientation.Vertical };
            stack.Children.Add(block);
            var root = new VisualRoot(stack, Dim, Dim);

            ((IMeasurableComponent)root).Measure(new Size<double>(Dim, Dim));
            ((IMeasurableComponent)root).Arrange(new Rect(0, 0, Dim, Dim));
            Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");
            TreeLoop.MarksOf(root).Clear();

            Assert.That(Ink(Pixels(renderer)), Is.GreaterThan(0),
                "a bake has only the frame it was asked for - its text cannot be left for later");
        }
        finally
        {
            FontAtlasStore.SynchronousFill = wasSynchronous;
        }
    }
}
