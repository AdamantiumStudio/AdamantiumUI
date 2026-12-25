using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

// Glyphs of attributed text take their own colors on both text paths; glyphs without one take the element's.
[TestFixture]
[Category("Gpu")]
public class AttributedTextColorRenderTests
{
    private const int Width = 220;
    private const int Height = 48;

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

    private sealed class AttributedTextView : MeasurableUIComponent
    {
        private readonly AttributedText _text;
        private readonly TextLayout _layout;
        private readonly Brush _foreground;

        public AttributedTextView(AttributedText text, Brush foreground = null)
        {
            _text = text;
            _foreground = foreground ?? Brushes.White;
            var font = DefaultFontFamily;
            _layout = new TextLayout(font.Typeface, font.Fonts[0]);
        }

        protected override Size<double> MeasureOverride(Size<double> availableSize)
        {
            return _layout.ProcessText(_text, 30, new Size<double>(double.NaN, double.NaN), TextWrapping.NoWrap,
                TextTrimming.None, HorizontalTextAlignment.Left, VerticalTextAlignment.Top);
        }

        protected override void OnRender(IDrawingContext context)
        {
            var parameters = new TextRenderingParameters
            {
                HorizontalTextAlignment = HorizontalTextAlignment.Left,
                VerticalTextAlignment = VerticalTextAlignment.Top,
                TextWrapping = TextWrapping.NoWrap,
                TextTrimming = TextTrimming.None,
                Color = Colors.White,
                TextArea = new Rectangle<int>(new Vector2F().As<int>(), DesiredSize.As<int>())
            };
            context.ForControl(this).DrawText(parameters, DesiredSize, _layout, _foreground, Brushes.Transparent,
                Brushes.Transparent);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void EachRangeDrawsInItsOwnColor(bool batched)
    {
        var text = new AttributedText("HHHH HHHH HHHH")
            .Apply(0, 4, new TextAttributes { Foreground = Colors.Red })
            .Apply(5, 4, new TextAttributes { Foreground = Colors.Lime });
        var (red, green, white) = CountColors(Draw(new AttributedTextView(text), batched));

        Assert.That(red, Is.GreaterThan(20), "the first word is red");
        Assert.That(green, Is.GreaterThan(20), "the second word is green");
        Assert.That(white, Is.GreaterThan(20), "the third word takes the element's white");
    }

    [Test]
    public void TranslucentText_IsAsFaintAsItsColorSays([Values] bool batched, [Values] TranslucentBy by)
    {
        const int half = 128;
        var faint = new Color(255, 255, 255, half);
        var text = new AttributedText("HHHH");
        if (by == TranslucentBy.Range)
        {
            text = text.Apply(0, 4, new TextAttributes { Foreground = faint });
        }

        var view = new AttributedTextView(text, by == TranslucentBy.Foreground ? new SolidColorBrush(faint) : null)
        {
            Opacity = by == TranslucentBy.Element ? half / 255.0 : 1
        };

        Assert.That(Draw(view, batched).Where((_, at) => at % 4 == 0).Max(), Is.EqualTo(half).Within(2),
            "the middle of a stem, over black");
    }

    private static byte[] Draw(AttributedTextView view, bool batched)
    {
        var device = GpuTestDevice.Device;
        var factory = new RenderUnitFactory(device, new FontResourceFactory());
        using var renderer = new OffscreenTestRenderer(device, factory, Width, Height) { ClearColor = Colors.Black };
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.Children.Add(view);
        var root = new VisualRoot(stack, Width, Height);

        var wasBatched = FontRenderer.UseTextBatch;
        var wasSynchronous = FontAtlasStore.SynchronousFill;
        FontRenderer.UseTextBatch = batched;
        FontAtlasStore.SynchronousFill = true;
        try
        {
            ((IMeasurableComponent)root).Measure(new Size<double>(Width, Height));
            ((IMeasurableComponent)root).Arrange(new Rect(0, 0, Width, Height));
            Assert.That(renderer.RenderFrame(root), Is.True, "off-screen frame must render");
            TreeLoop.MarksOf(root).Clear();

            using var image = renderer.RenderTarget.ResolveTexture.ToImage();
            var pixels = new byte[(int)image.TotalSizeInBytes];
            Marshal.Copy(image.DataPointer, pixels, 0, pixels.Length);
            return pixels;
        }
        finally
        {
            FontRenderer.UseTextBatch = wasBatched;
            FontAtlasStore.SynchronousFill = wasSynchronous;
        }
    }

    private static (int Red, int Green, int White) CountColors(byte[] pixels)
    {
        int red = 0, green = 0, white = 0;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            int b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
            if (r > 150 && g < 60 && b < 60)
            {
                red++;
            }
            else if (g > 150 && r < 60 && b < 60)
            {
                green++;
            }
            else if (r > 150 && g > 150 && b > 150)
            {
                white++;
            }
        }

        return (red, green, white);
    }
}
