using System;
using System.IO;
using System.Linq;
using Adamantium.Imaging;
using Adamantium.UI.Controls;
using Image = Adamantium.UI.Controls.Image;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UITests.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A still picture is drawn from its source, so every image showing it shares one texture.</summary>
[TestFixture]
public class ImageDrawsItsSourceTests
{
    private sealed class Recorder : IDrawingContext
    {
        public RecordingDrawingSession Session { get; } = new();

        public IDrawingSession ForControl(IUIComponent component) => Session;
    }

    private static string Texture(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "Adamantium.UI.Sandbox.Content", "Textures", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException("could not find Adamantium.UI.Sandbox.Content/Textures/" + name);
    }

    private static ImageSource DrawnPicture(Image image)
    {
        var recorder = new Recorder();
        var window = new Window { Width = 400, Height = 300, Content = image };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        image.Render(recorder);

        return recorder.Session.Rectangles.Select(r => r.Brush).OfType<ImageBrush>().Single().Source;
    }

    private static ImageSource DrawnAgain(Image image)
    {
        var recorder = new Recorder();
        image.InvalidateRender(false);
        image.Render(recorder);

        return recorder.Session.Rectangles.Select(r => r.Brush).OfType<ImageBrush>().Single().Source;
    }

    [Test]
    public void TwoImagesOfOneStillPictureDrawThePictureItself()
    {
        var picture = new BitmapImage(BitmapLoader.Load(Texture("texture2.jpg")));

        Assert.Multiple(() =>
        {
            Assert.That(DrawnPicture(new Image { Width = 64, Height = 64, Source = picture }), Is.SameAs(picture),
                "the image drew a copy of the picture, and a copy is a texture of its own");
            Assert.That(DrawnPicture(new Image { Width = 64, Height = 64, Source = picture }), Is.SameAs(picture),
                "a second image of the same picture drew a second copy");
        });
    }

    [Test]
    public void APictureLargerThanTheContentLimit_IsDrawnShrunk_AndKeepsItsOwnPixels()
    {
        var pixels = new byte[1024 * 512 * 4];
        var picture = new BitmapImage(new FrameBitmap(1024, 512, SurfaceFormat.R8G8B8A8.UNorm, [pixels]));
        var image = new Image { Width = 64, Height = 64, Source = picture, ContentPixelLimit = 256 };

        var drawn = (BitmapSource)DrawnPicture(image);

        Assert.Multiple(() =>
        {
            Assert.That((drawn.PixelWidth, drawn.PixelHeight), Is.EqualTo((256u, 128u)));
            Assert.That((drawn.Width, drawn.Height), Is.EqualTo((picture.Width, picture.Height)), "its size in the layout");
            Assert.That(picture.PixelBytes, Is.SameAs(pixels), "the source still has its own pixels");
            Assert.That(DrawnAgain(image), Is.SameAs(drawn), "the copy is made once");
        });
    }

    [Test]
    public void APictureDrawnAtItsOwnSize_IsNotShrunk()
    {
        var picture = new BitmapImage(new FrameBitmap(1024, 512, SurfaceFormat.R8G8B8A8.UNorm, [new byte[1024 * 512 * 4]]));

        Assert.That(DrawnPicture(new Image
        {
            Width = 64,
            Height = 64,
            Source = picture,
            ContentPixelLimit = 256,
            Stretch = Stretch.None
        }), Is.SameAs(picture));
    }

    // Its edges on whole pixels: one through the middles of pixels was drawn with a step in it.
    [TestCase(Stretch.Uniform, 160)]
    [TestCase(Stretch.None, 100)]
    public void APictureWithMargins_StandsOnWholePixels(Stretch stretch, double size)
    {
        var picture = new BitmapImage(new FrameBitmap(100, 100, SurfaceFormat.R8G8B8A8.UNorm, [new byte[100 * 100 * 4]]));
        var image = new Image { Width = 280.5, Height = 160, Source = picture, Stretch = stretch };
        var recorder = new Recorder();
        var window = new Window
        {
            Width = 400, Height = 300, Content = image, DpiScale = new Adamantium.Mathematics.Vector2<double>(1.5, 1.5),
        };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        image.Render(recorder);

        var brush = (ImageBrush)recorder.Session.Rectangles.Single().Brush;
        var left = (image.WorldTransform.M41 + brush.Viewport.X) * 1.5;
        var right = left + brush.Viewport.Width * 1.5;

        Assert.Multiple(() =>
        {
            Assert.That(brush.ViewportUnits, Is.EqualTo(BrushMappingMode.Absolute));
            Assert.That(left, Is.EqualTo(Math.Round(left)).Within(1e-3));
            Assert.That(right, Is.EqualTo(Math.Round(right)).Within(1e-3));
            Assert.That(brush.Viewport.Width, Is.EqualTo(size).Within(0.7));
        });
    }

    // In a slot larger than it, a picture that is only ever shrunk keeps its size, as its layout says.
    [Test]
    public void APictureOnlyShrunk_IsNotDrawnLarger()
    {
        var picture = new BitmapImage(new FrameBitmap(64, 32, SurfaceFormat.R8G8B8A8.UNorm, [new byte[64 * 32 * 4]]));
        var recorder = new Recorder();
        var image = new Image
        {
            Width = 200, Height = 200, Source = picture, StretchDirection = StretchDirection.DownOnly,
        };
        var window = new Window { Width = 400, Height = 300, Content = image };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        image.Render(recorder);

        var brush = (ImageBrush)recorder.Session.Rectangles.Single().Brush;

        Assert.That((brush.Viewport.Width, brush.Viewport.Height), Is.EqualTo((64.0, 32.0)));
    }

    // One that is only ever enlarged is not shrunk to the element: it is cut by it.
    [Test]
    public void APictureOnlyEnlarged_IsNotDrawnSmaller()
    {
        var picture = new BitmapImage(new FrameBitmap(300, 200, SurfaceFormat.R8G8B8A8.UNorm, [new byte[300 * 200 * 4]]));
        var recorder = new Recorder();
        var image = new Image { Width = 100, Height = 100, Source = picture, StretchDirection = StretchDirection.UpOnly };
        var window = new Window { Width = 400, Height = 300, Content = image };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        image.Render(recorder);

        var brush = (ImageBrush)recorder.Session.Rectangles.Single().Brush;

        Assert.That((brush.Viewport.X, brush.Viewport.Width, brush.Viewport.Height), Is.EqualTo((-100.0, 300.0, 200.0)));
    }

    [Test]
    public void APictureWithinTheContentLimit_IsDrawnItself()
    {
        var picture = new BitmapImage(new FrameBitmap(64, 32, SurfaceFormat.R8G8B8A8.UNorm, [new byte[64 * 32 * 4]]));

        Assert.That(DrawnPicture(new Image { Width = 64, Height = 64, Source = picture, ContentPixelLimit = 256 }),
            Is.SameAs(picture));
    }

    [Test]
    public void TwoImagesOfOneMipLevelDrawTheSameFrame()
    {
        var picture = new BitmapImage(BitmapLoader.Load(Texture("balls.dds")));
        Assume.That(picture.MipLevelsCount, Is.GreaterThan(1), "precondition: the file has mip levels");

        var first = DrawnLevel(new Image { Width = 64, Height = 64, Source = picture, MipLevel = 1 }, picture);
        var second = DrawnLevel(new Image { Width = 64, Height = 64, Source = picture, MipLevel = 1 }, picture);

        Assert.That(first, Is.Not.SameAs(picture), "the level was never drawn");
        Assert.That(second, Is.SameAs(first), "each image of the same mip level built its own frame and texture");
    }

    [Test]
    public void AJpeg2000PictureIsDrawnAtTheChosenResolutionAndQuality()
    {
        var picture = new BitmapImage(BitmapLoader.Load(Texture("photo-layers.jp2")));
        var image = new Image { Width = 64, Height = 64, Source = picture, MipLevel = 3, QualityLevel = 2 };

        var drawn = DrawnLevel(image, picture);

        Assert.That((image.MipLevelCount, image.QualityLevelCount), Is.EqualTo((6u, 4u)));
        Assert.That((drawn.Width, drawn.Height), Is.EqualTo((200.0, 155.0)), "1600 x 1238 three times halved");
        Assert.That(drawn, Is.SameAs(picture.FindLevel(3, 2)));
    }

    [Test]
    public void AMipLevelThePictureHoldsIsDrawnAtOnce()
    {
        var picture = new BitmapImage(BitmapLoader.Load(Texture("balls.dds")));

        var drawn = DrawnPicture(new Image { Width = 64, Height = 64, Source = picture, MipLevel = 1 });

        Assert.That(drawn, Is.SameAs(picture.FindLevel(1, 0)), "no trip off the thread for a level already decoded");
    }

    [Test]
    public void ANewSourceDropsTheLevelOfTheOldOne()
    {
        var jpeg2000 = new BitmapImage(BitmapLoader.Load(Texture("photo-layers.jp2")));
        var image = new Image { Width = 64, Height = 64, Source = jpeg2000, MipLevel = 2 };
        Assume.That(DrawnLevel(image, jpeg2000), Is.Not.SameAs(jpeg2000), "precondition: the level was drawn");
        var plain = new BitmapImage(BitmapLoader.Load(Texture("texture2.jpg")));

        image.Source = plain;

        Assert.That(DrawnAgain(image), Is.SameAs(plain));
        Assert.That((image.MipLevelCount, image.QualityLevelCount), Is.EqualTo((0u, 1u)));
    }

    [Test]
    public void AQualityLevelThePictureDoesNotHaveDrawsTheFullPicture()
    {
        var picture = new BitmapImage(BitmapLoader.Load(Texture("texture2.jpg")));

        var drawn = DrawnPicture(new Image { Width = 64, Height = 64, Source = picture, QualityLevel = 2 });

        Assert.That(drawn, Is.SameAs(picture));
    }

    private static ImageSource DrawnLevel(Image image, BitmapImage picture)
    {
        var drawn = DrawnPicture(image);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (ReferenceEquals(drawn, picture) && watch.Elapsed < TimeSpan.FromSeconds(10))
        {
            System.Threading.Thread.Sleep(10);
            drawn = DrawnAgain(image);
        }

        return drawn;
    }
}
