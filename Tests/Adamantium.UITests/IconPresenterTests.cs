using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Drawings;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Extensions;
using Adamantium.UI.Input;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>An icon is path data or a picture, and the presenter draws either: path data stroked in its color, a picture
/// as it is. Until it, a picture handed to the themes' icon slot went into a Path's Data and drew nothing.</summary>
[TestFixture]
public class IconPresenterTests
{
    private static IconPresenter Shown(object icon, Brush stroke = null)
    {
        var presenter = new IconPresenter { Icon = icon, Stroke = stroke };
        var window = new Window
        {
            Width = 100, Height = 100, Content = presenter, UIContext = IUIContext.Create(new Adamantium.UI.Core.Dispatcher.UIDispatcher(), null, null, new DragSession())
        };
        WindowExtension.UpdateTree(window);
        TreeLoop.Flush(window);
        return presenter;
    }

    [Test]
    public void PathText_IsStrokedInItsColor()
    {
        var stroke = new SolidColorBrush(Colors.Coral);
        var presenter = Shown("M8,2 L14,5 L14,11 L8,14 L2,11 L2,5 Z", stroke);

        Assert.That(presenter.Child, Is.InstanceOf<Path>());
        var path = (Path)presenter.Child;
        Assert.That(path.Data, Is.Not.Null);
        Assert.That(path.Stroke, Is.SameAs(stroke));
    }

    [Test]
    public void AGeometry_IsStrokedAsItIs()
    {
        var geometry = new RectangleGeometry { Rect = new Rect(2, 2, 12, 12) };
        var presenter = Shown(geometry);

        Assert.That(((Path)presenter.Child).Data, Is.SameAs(geometry));
    }

    [Test]
    public void APicture_IsDrawnAsAPicture()
    {
        var picture = new DrawingImage
        {
            Drawing = new GeometryDrawing { Geometry = new RectangleGeometry { Rect = new Rect(0, 0, 16, 16) } }
        };
        var presenter = Shown(picture);

        Assert.That(presenter.Child, Is.InstanceOf<Image>());
        Assert.That(((Image)presenter.Child).Source, Is.SameAs(picture));
    }

    [Test]
    public void ANewColor_ReachesTheStroke()
    {
        var presenter = new IconPresenter { Icon = "M2,2 L14,14" };
        var window = new Window
        {
            Width = 100, Height = 100, Content = presenter, UIContext = IUIContext.Create(new Adamantium.UI.Core.Dispatcher.UIDispatcher(), null, null, new DragSession())
        };
        WindowExtension.UpdateTree(window);
        var stroke = new SolidColorBrush(Colors.Teal);

        presenter.Stroke = stroke;
        WindowExtension.UpdateTree(window);

        Assert.That(((Path)presenter.Child).Stroke, Is.SameAs(stroke));
    }

    // Drawn on a square of 16, shown at 48: three times as large, its margins and its stroke with it.
    [Test]
    public void PathText_WithItsSize_IsScaledToThePresenter()
    {
        var presenter = new IconPresenter { Icon = "M4,8 L12,8", Width = 48, Height = 48, PathSize = 16 };
        var window = new Window { Width = 100, Height = 100, Content = presenter };
        WindowExtension.UpdateTree(window);
        TreeLoop.Flush(window);

        var path = (Path)((Viewbox)presenter.Child).Child;
        var across = path.WorldTransform.M11;
        var left = path.WorldTransform.M41 - presenter.WorldTransform.M41;

        Assert.Multiple(() =>
        {
            Assert.That(across, Is.EqualTo(3).Within(1e-3));
            Assert.That(left, Is.EqualTo(0).Within(1e-3), "its margins are the square's");
            Assert.That(path.Stroke, Is.SameAs(presenter.Foreground));
        });

        presenter.Stroke = new SolidColorBrush(Colors.Coral);
        TreeLoop.Flush(window);
        Assert.That(path.Stroke, Is.SameAs(presenter.Stroke));
    }

    [Test]
    public void NoIcon_DrawsNothing()
    {
        var presenter = Shown("M2,2 L14,14");

        presenter.Icon = null;

        Assert.That(presenter.Child, Is.Null);
    }

    [Test]
    public void PathText_WithNoStroke_IsInTheTextsColor()
    {
        var presenter = Shown("M2,2 L14,14");
        presenter.Foreground = new SolidColorBrush(Colors.Teal);
        TreeLoop.Flush(presenter);

        Assert.That(((Path)presenter.Child).Stroke, Is.SameAs(presenter.Foreground));

        presenter.Stroke = new SolidColorBrush(Colors.Coral);
        TreeLoop.Flush(presenter);

        Assert.That(((Path)presenter.Child).Stroke, Is.SameAs(presenter.Stroke));
    }

}
