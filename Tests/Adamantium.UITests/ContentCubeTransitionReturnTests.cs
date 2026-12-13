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

// A page that left by a cube comes back face-on, its own transform as it was: kept alive, it is shown again, not edge-on.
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

    [Test]
    public void APageThatLeftByACube_IsFaceOnAgain_WithItsOwnTransform()
    {
        var presenter = new ContentPresenter
        {
            ContentTransition = ContentTransition.CubeLeft, TransitionDuration = 0.2, UIContext = TreeLoop.Context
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
            Assert.That(own.RotationCenterX, Is.EqualTo(7));
            Assert.That(own.RotationCenterY, Is.EqualTo(9));
            Assert.That(own.RotationCenterZ, Is.EqualTo(0));
            Assert.That(own.Perspective, Is.EqualTo(0));
        });
    }
}
