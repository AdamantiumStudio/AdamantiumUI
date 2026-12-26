using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Templates;
using NUnit.Framework;

namespace Adamantium.UITests;

[TestFixture]
public class ParkedVisualsReleaseTests
{
    private static readonly object Owner = new();

    [SetUp]
    [TearDown]
    public void ResetStore()
    {
        TreeLoop.Parked.Clear();
    }

    [Test]
    public void Release_DiscardsARequiredViewAndItsChildren()
    {
        var key = new object();
        var child = new Border();
        var view = new ParkedView { Child = child };
        TreeLoop.Parked.Keep(Owner, key, view);

        TreeLoop.Parked.ReleaseAbsent(Owner, _ => false);

        Assert.That(TreeLoop.Parked.TryTake(Owner, key, null, out _, out _, out _, out _), Is.False);
        Assert.That(view.IsDiscarded, Is.True);
        Assert.That(child.IsDiscarded, Is.True);
    }

    [Test]
    public void Release_KeepsWhatTheOwnerStillHolds()
    {
        var released = new object();
        var held = new object();
        var heldView = new ParkedView();
        TreeLoop.Parked.Keep(Owner, released, new ParkedView());
        TreeLoop.Parked.Keep(Owner, held, heldView);

        TreeLoop.Parked.ReleaseAbsent(Owner, key => key == held);

        Assert.That(heldView.IsAwaitingReturn, Is.True);
        Assert.That(TreeLoop.Parked.TryTake(Owner, held, null, out _, out _, out _, out _), Is.True);
        Assert.That(TreeLoop.Parked.TryTake(Owner, released, null, out _, out _, out _, out _), Is.False);
    }

    [Test]
    public void Release_LeavesAnotherOwnersViews()
    {
        var key = new object();
        var otherOwner = new object();
        TreeLoop.Parked.Keep(otherOwner, key, new ParkedView());

        TreeLoop.Parked.ReleaseAbsent(Owner, _ => false);

        Assert.That(TreeLoop.Parked.TryTake(otherOwner, key, null, out _, out _, out _, out _), Is.True);
    }

    // A second view parked for the same content - a page built late for a tab already left - takes the place of the
    // first, which nobody can ask for any more: it goes, not left parked for ever.
    [Test]
    public void Keep_LetsGoOfTheViewItReplaces()
    {
        var key = new object();
        var first = new ParkedView();
        var second = new ParkedView();
        TreeLoop.Parked.Keep(Owner, key, first);

        TreeLoop.Parked.Keep(Owner, key, second);

        Assert.Multiple(() =>
        {
            Assert.That(first.IsDiscarded, Is.True, "the replaced view goes");
            Assert.That(TreeLoop.Parked.TryTake(Owner, key, null, out var taken, out _, out _, out _), Is.True);
            Assert.That(taken, Is.SameAs(second));
        });
    }

    // Views filed under another owner land on a slot that owner filled itself: the one there goes, as a park over it
    // would, and is not left unreachable and never released.
    [Test]
    public void MoveOwner_LetsGoOfTheViewItLandsOn()
    {
        var key = new object();
        var from = new object();
        var moving = new ParkedView();
        var there = new ParkedView();
        TreeLoop.Parked.Keep(from, key, moving);
        TreeLoop.Parked.Keep(Owner, key, there);

        TreeLoop.Parked.MoveOwner(from, Owner);

        Assert.Multiple(() =>
        {
            Assert.That(there.IsDiscarded, Is.True, "the view it lands on goes");
            Assert.That(TreeLoop.Parked.TryTake(Owner, key, null, out var taken, out _, out _, out _), Is.True);
            Assert.That(taken, Is.SameAs(moving), "the moved one waits there");
            Assert.That(TreeLoop.Parked.Holds(Owner, key), Is.False, "and nothing else");
        });
    }

    [Test]
    public void Clear_DiscardsWhatWasParked()
    {
        var view = new ParkedView();
        TreeLoop.Parked.Keep(Owner, new object(), view);

        TreeLoop.Parked.Clear();

        Assert.That(view.IsDiscarded, Is.True);
    }

    // A theme swap rebuilds the presenter a cached view was built in. Still naming the old presenter as its templated
    // parent once taken up by the new one, the view held it - and through it the whole old template it sat in.
    [Test]
    public void AParkedViewTakenUpByAnotherPresenter_NamesThatPresenter()
    {
        var owner = new Border();
        var template = new DataTemplate(() => new TemplateResult { RootComponent = new ParkedView() });
        var page = new object();
        var first = new ContentPresenter { UIContext = TreeLoop.Context, ContentTemplate = template, Content = page, TemplatedParent = owner };
        first.Measure(new Size<double>(100, 100));
        var view = (ParkedView)first.VisualChildren.Single();
        Assume.That(view.TemplatedParent, Is.SameAs(first));

        // Another page, through another template, as a gallery's pages are: one template would just re-point the view.
        first.ContentTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border() });
        first.Content = new object();
        first.Measure(new Size<double>(100, 100), force: true);
        Assume.That(view.IsAwaitingReturn, "the page left is parked");

        DiscardedVisuals.Publish(first);
        while (TreeLoop.Discards.Drain(64) > 0) { }

        var second = new ContentPresenter { UIContext = TreeLoop.Context, ContentTemplate = template, Content = page, TemplatedParent = owner };
        second.Measure(new Size<double>(100, 100));

        Assert.Multiple(() =>
        {
            Assert.That(second.VisualChildren.Single(), Is.SameAs(view), "the page comes back");
            Assert.That(view.TemplatedParent, Is.SameAs(second), "it names the presenter that took it up");
        });
    }

    // Tabs bound to items share one content template. The presenter reused the page it built for the first item for the
    // second - one browser page showed every tab in turn, reloading each time - instead of keeping it for the first.
    [Test]
    public void OneTemplateForTwoItems_KeepsAPageForEach()
    {
        var template = new DataTemplate(() => new TemplateResult { RootComponent = new ParkedView() });
        var firstItem = new object();
        var secondItem = new object();
        var owner = new TabControl { UIContext = TreeLoop.Context };
        owner.Items.Add(firstItem);
        owner.Items.Add(secondItem);
        var presenter = new ContentPresenter { UIContext = TreeLoop.Context, ContentTemplate = template, Content = firstItem, TemplatedParent = owner };
        presenter.Measure(new Size<double>(100, 100));
        var firstPage = (ParkedView)presenter.VisualChildren.Single();

        presenter.Content = secondItem;
        presenter.Measure(new Size<double>(100, 100), force: true);
        var secondPage = (ParkedView)presenter.VisualChildren.Single();

        presenter.Content = firstItem;
        presenter.Measure(new Size<double>(100, 100), force: true);

        Assert.Multiple(() =>
        {
            Assert.That(secondPage, Is.Not.SameAs(firstPage), "the second item gets a page of its own");
            Assert.That(secondPage.DataContext, Is.SameAs(secondItem));
            Assert.That(firstPage.IsAwaitingReturn, Is.False, "the first page is taken back up");
            Assert.That(presenter.VisualChildren.Single(), Is.SameAs(firstPage), "the first item gets its page back");
            Assert.That(firstPage.DataContext, Is.SameAs(firstItem));
            Assert.That(secondPage.IsAwaitingReturn, Is.True, "the second page waits for its item");
        });
    }

    // A tab authored as a TabItem shows its Content, which is not one of the items: a cached view there was let go on every
    // visit elsewhere - a browser's pages reloaded each time its tab came back.
    [Test]
    public void ACachedViewInATabItem_IsParkedWhileAway_AndGoesWithItsTab()
    {
        var (owner, tab, view, presenter) = TwoTabsAwayFromTheFirst();
        var parkedWhileAway = view.IsAwaitingReturn;

        presenter.Content = view;
        presenter.Measure(new Size<double>(100, 100), force: true);
        var back = presenter.VisualChildren.Single();

        presenter.Content = owner.Items.OfType<TabItem>().Last().Content;
        presenter.Measure(new Size<double>(100, 100), force: true);
        owner.Items.Remove(tab);
        var discardedWithTheTabAlive = view.IsDiscarded;
        DiscardedVisuals.Publish(tab);
        while (TreeLoop.Discards.Drain(64) > 0) { }

        Assert.Multiple(() =>
        {
            Assert.That(parkedWhileAway, Is.True, "away, the view waits for its tab");
            Assert.That(back, Is.SameAs(view), "and comes back as it was");
            Assert.That(discardedWithTheTabAlive, Is.False, "the tab owns its page: out of the strip, it may go to another");
            Assert.That(view.IsDiscarded, Is.True, "the tab gone, its page goes");
        });
    }

    // Docking moves a pane by taking it out of its group and putting it in again, here or in another group: its page, not
    // shown, must come through whole.
    [Test]
    public void ATabTakenOutAndPutBack_KeepsItsPage()
    {
        var (owner, tab, view, _) = TwoTabsAwayFromTheFirst();

        owner.Items.Remove(tab);
        var elsewhere = new TabControl { UIContext = TreeLoop.Context };
        elsewhere.Items.Add(tab);

        Assert.Multiple(() =>
        {
            Assert.That(view.IsDiscarded, Is.False);
            Assert.That(view.IsAwaitingReturn, Is.False, "no longer parked: the strip it waited for let it go");
            Assert.That(TreeLoop.Parked.TryTake(owner, view, null, out _, out _, out _, out _), Is.False);
        });
    }

    [Test]
    public void ATabGivenOtherContentWhileAway_LetsItsOldPageGo_WithoutDiscardingIt()
    {
        var (owner, tab, view, _) = TwoTabsAwayFromTheFirst();

        tab.Content = new Border();

        Assert.Multiple(() =>
        {
            Assert.That(view.IsDiscarded, Is.False, "the element is whoever gave it's, to show again");
            Assert.That(view.IsAwaitingReturn, Is.False);
            Assert.That(TreeLoop.Parked.TryTake(owner, view, null, out _, out _, out _, out _), Is.False, "nothing parked for it");
        });
    }

    // Two tabs authored as TabItems, the first one's cached page left for the second's.
    private static (TabControl owner, TabItem tab, ParkedView view, ContentPresenter presenter) TwoTabsAwayFromTheFirst()
    {
        var view = new ParkedView();
        var other = new Border();
        var owner = new TabControl { UIContext = TreeLoop.Context };
        var tab = new TabItem { Content = view };
        owner.Items.Add(tab);
        owner.Items.Add(new TabItem { Content = other });
        var presenter = new ContentPresenter { UIContext = TreeLoop.Context, Content = view, TemplatedParent = owner };
        presenter.Measure(new Size<double>(100, 100));

        presenter.Content = other;
        presenter.Measure(new Size<double>(100, 100), force: true);
        return (owner, tab, view, presenter);
    }

    // Outside an owner of items nothing lets a held page go with its content: one page follows the content, as before,
    // rather than a page held for good for every content ever shown.
    [Test]
    public void OneTemplateOutsideAnOwnerOfItems_ReusesItsPage()
    {
        var template = new DataTemplate(() => new TemplateResult { RootComponent = new ParkedView() });
        var presenter = new ContentPresenter { UIContext = TreeLoop.Context, ContentTemplate = template, Content = new object(), TemplatedParent = new Border() };
        presenter.Measure(new Size<double>(100, 100));
        var page = presenter.VisualChildren.Single();

        var next = new object();
        presenter.Content = next;
        presenter.Measure(new Size<double>(100, 100), force: true);

        Assert.Multiple(() =>
        {
            Assert.That(presenter.VisualChildren.Single(), Is.SameAs(page));
            Assert.That(((ParkedView)page).DataContext, Is.SameAs(next));
            Assert.That(TreeLoop.Parked.TryTake(presenter.TemplatedParent, next, null, out _, out _, out _, out _), Is.False,
                "nothing parked");
        });
    }

    [Test]
    public void MoveOwner_FilesWhatWasParkedUnderTheNewOwner()
    {
        var key = new object();
        var other = new object();
        var view = new ParkedView();
        TreeLoop.Parked.Keep(Owner, key, view);

        TreeLoop.Parked.MoveOwner(Owner, other);

        Assert.Multiple(() =>
        {
            Assert.That(TreeLoop.Parked.TryTake(Owner, key, null, out _, out _, out _, out _), Is.False);
            Assert.That(TreeLoop.Parked.TryTake(other, key, null, out var taken, out _, out _, out _), Is.True);
            Assert.That(taken, Is.SameAs(view));
        });
    }

    private class ParkedView : Border
    {
        public override NavigationCacheMode KeepAlive => NavigationCacheMode.Required;
    }
}
