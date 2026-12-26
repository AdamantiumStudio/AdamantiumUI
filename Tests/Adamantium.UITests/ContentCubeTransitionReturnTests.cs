using System.Diagnostics;
using System.Threading;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.UITests;

// A page that left comes back as it was, its own transform untouched: still alive, it is shown again in place.
[TestFixture]
public class ContentCubeTransitionReturnTests
{
    private static readonly Size<double> Host = new(400, 300);

    private static void Frame(ContentPresenter presenter, double tick)
    {
        presenter.Dispatcher?.Drain();
        presenter.Measure(Host);
        presenter.Arrange(new Rect(0, 0, Host.Width, Host.Height));
        TreeLoop.Animations.Tick(tick);
        TreeLoop.Compositor.StartPending();
    }

    // Whatever way it left - a slide holds the page off to the side, a cube turned edge-on - it comes back as it was: still
    // alive and brought in the next time another way, it is not where the last transition left it.
    [TestCase(ContentTransition.CubeLeft)]
    [TestCase(ContentTransition.SlideLeft)]
    [TestCase(ContentTransition.SlideUp)]
    public void APageThatLeft_IsBackInPlace_WithItsOwnTransform(ContentTransition way)
    {
        var presenter = new ContentPresenter
        {
            ContentTransition = way, TransitionDuration = 0.2, UIContext = TreeLoop.Context
        };
        var window = new Window { UIContext = TreeLoop.Context, Width = 400, Height = 300, Content = presenter };
        ((IMeasurableComponent)window).Measure(Host);
        var own = new Transform { RotationCenterX = 7, RotationCenterY = 9, Perspective = 0 };
        var first = new Border { Width = 400, Height = 300, RenderTransform = own };
        presenter.Content = first;
        Frame(presenter, 0);

        presenter.Content = new Border { Width = 400, Height = 300 };
        Frame(presenter, 0);
        var clock = Stopwatch.StartNew();
        while (presenter.VisualChildren.Count > 1 && clock.Elapsed.TotalSeconds < 5)
        {
            Thread.Sleep(10);
            Frame(presenter, 0.05);
        }

        Assert.Multiple(() =>
        {
            Assert.That(presenter.VisualChildren.Count, Is.EqualTo(1), "the turn is over");
            Assert.That(own.RotationY, Is.EqualTo(0), "face-on again");
            Assert.That(own.TranslateX, Is.EqualTo(0), "not held off to the side");
            Assert.That(own.TranslateY, Is.EqualTo(0));
            Assert.That(own.RotationCenterX, Is.EqualTo(7));
            Assert.That(own.RotationCenterY, Is.EqualTo(9));
            Assert.That(own.RotationCenterZ, Is.EqualTo(0));
            Assert.That(own.Perspective, Is.EqualTo(0));
            Assert.That(first.Opacity, Is.EqualTo(1), "not left faded");
        });
    }
}
