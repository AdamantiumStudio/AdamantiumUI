using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Drawings;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UITests.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A picture that reaches past the room it is given is cut off by it, and takes no more than that room.</summary>
[TestFixture]
public class ImageRoomTests
{
    private sealed class Recorder : IDrawingContext
    {
        public RecordingDrawingSession Session { get; } = new();

        public IDrawingSession ForControl(IUIComponent component) => Session;
    }

    private static BitmapSource Photo() =>
        new(160, 90, 1, 1, Adamantium.Imaging.SurfaceFormat.B8G8R8A8.UNorm, new byte[160 * 90 * 4]);

    [TestCase(Stretch.UniformToFill)]
    [TestCase(Stretch.None)]
    public void APictureOfAGivenSize_TakesThatSize(Stretch stretch)
    {
        var image = new Image { Width = 60, Height = 60, Stretch = stretch, Source = Photo() };

        image.Measure(new Size<double>(double.PositiveInfinity, double.PositiveInfinity));

        Assert.That(image.DesiredSize, Is.EqualTo(new Size<double>(60, 60)));
    }

    [Test]
    public void PicturesInARow_StandByTheSizeTheyWereGiven()
    {
        var images = Enumerable.Range(0, 3)
            .Select(_ => new Image { Width = 60, Height = 60, Stretch = Stretch.UniformToFill, Source = Photo() })
            .ToArray();
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        foreach (var image in images) row.Children.Add(image);
        var window = new Window { Width = 400, Height = 300, Content = row };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);

        Assert.Multiple(() =>
        {
            Assert.That(images.Select(image => image.Bounds.X), Is.EqualTo(new[] { 0.0, 60, 120 }));
            Assert.That(images.Select(image => image.Bounds.Size), Has.All.EqualTo(new Size<double>(60, 60)));
        });
    }

    // Without a size of its own along one way, it is as long that way as its fit makes it.
    [Test]
    public void APictureOfAGivenWidth_IsAsHighAsItsFit()
    {
        var image = new Image { Width = 320, Stretch = Stretch.UniformToFill, Source = Photo() };

        image.Measure(new Size<double>(400, double.PositiveInfinity));

        Assert.That(image.DesiredSize, Is.EqualTo(new Size<double>(320, 180)));
    }

    [TestCase(Stretch.None, 20, 1)]
    [TestCase(Stretch.UniformToFill, 20, 1)]
    [TestCase(Stretch.Uniform, 10, 0)]
    public void ADrawing_KeepsItsProportions_CutAtTheEdge(Stretch stretch, double width, int cuts)
    {
        // 20 by 10, in a room of 10 by 10.
        var drawing = new DrawingImage
        {
            Drawing = new GeometryDrawing
            {
                Geometry = new RectangleGeometry { Rect = new Rect(0, 0, 20, 10) }, Brush = Brushes.Red
            }
        };
        var image = new Image { Width = 10, Height = 10, Stretch = stretch, Source = drawing };
        var window = new Window { Width = 100, Height = 100, Content = image };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        var recorder = new Recorder();

        image.Render(recorder);

        var transform = recorder.Session.Geometries.Single().Transform;
        Assert.Multiple(() =>
        {
            Assert.That(transform.M11 * 20, Is.EqualTo(width).Within(1e-4), "how wide it is drawn");
            Assert.That(transform.M22, Is.EqualTo(transform.M11).Within(1e-4), "not squeezed");
            Assert.That(recorder.Session.Groups, Has.Count.EqualTo(cuts));
            Assert.That(recorder.Session.GroupsOpen, Is.Zero, "every group ended");
        });
    }
}
