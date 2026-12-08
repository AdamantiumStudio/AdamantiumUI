using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Controls;
using NUnit.Framework;

namespace Adamantium.UITests;

// A discarded root whose presenter lives on must also be removed from its children, not just forgotten.
[TestFixture]
public class ContentPresenterDiscardSweepTests
{
    private static int VisualChildCount(IUIComponent c)
    {
        var n = 0;
        foreach (var _ in c.VisualChildren) n++;
        return n;
    }

    [Test]
    public void AContentDiscardedUnderALivingPresenter_LeavesNoChildBehind()
    {
        var presenter = new ContentPresenter();
        var body = new StackPanel();
        presenter.Content = body;
        presenter.Measure(new Size<double>(100, 100));

        Assert.That(VisualChildCount(presenter), Is.EqualTo(1), "the presenter is showing it to begin with");

        // The CONTENT is destroyed while the presenter lives on - a pane closing, a template torn down under a host
        // that was not. Marked, then DRAINED: the sweep runs off the drain, not off the mark (teardown is paid for in
        // the loop's idle time, which is the whole reason the queue exists).
        DiscardedVisuals.Publish(body);
        while (TreeLoop.Discards.Drain(64) > 0) { }

        Assert.That(VisualChildCount(presenter), Is.EqualTo(0),
            "a handle dropped without letting the child go leaves it in the tree, untracked and still drawn");
    }

    // MID-SLIDE, the view going out may be thrown away by whoever owned it; the one coming in stays.
    [Test]
    public void AnOutgoingContentReleasedMidSlide_LeavesTheIncomingOne()
    {
        var presenter = new ContentPresenter { ContentTransition = ContentTransition.SlideLeft };
        var going = new StackPanel();
        var coming = new StackPanel();
        presenter.Content = going;
        presenter.Measure(new Size<double>(100, 100));
        presenter.Content = coming;
        presenter.Measure(new Size<double>(100, 100));
        Assume.That(VisualChildCount(presenter), Is.EqualTo(2), "both are on screen while it slides");

        DiscardedVisuals.Publish(going);
        while (TreeLoop.Discards.Drain(64) > 0) { }

        Assert.Multiple(() =>
        {
            Assert.That(((IUIComponent)coming).VisualParent, Is.SameAs(presenter));
            Assert.That(coming.IsDiscarded, Is.False);
        });
    }

    // TAKEN by another parent, the root is no longer the presenter's to name: a field left pointing at it kept it alive
    // after its new home let it go.
    [Test]
    public void AContentTakenByAnotherParent_IsNoLongerNamedByThePresenter()
    {
        var presenter = new ContentPresenter();
        var body = new StackPanel();
        presenter.Content = body;
        presenter.Measure(new Size<double>(100, 100));

        var home = new Adamantium.UI.Controls.Decorators.Border { Child = body };

        var named = typeof(ContentPresenter).GetField("_currentRoot",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(presenter);

        Assert.Multiple(() =>
        {
            Assert.That(((IUIComponent)body).VisualParent, Is.SameAs(home));
            Assert.That(named, Is.Null);
        });
    }
}
