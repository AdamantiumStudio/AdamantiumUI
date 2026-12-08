using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Core.Collections;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Collections;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A VIEW OVER A SOURCE CHANGED ON ANOTHER THREAD - a search over a game world's entities - takes the changes in
/// on the UI thread, in the order they came, and never changes under it from the world's thread.</summary>
[TestFixture]
public class CollectionViewCrossThreadTests
{
    private TestLoop _loop;

    [SetUp]
    public void BeOnALoop() => _loop = new TestLoop();

    [TearDown]
    public void LeaveTheLoop() => _loop.Dispose();

    private static void OnAnotherThread(Action change) => Task.Run(change).Wait();

    [Test]
    public void AnItemAddedOnAnotherThread_ArrivesOnTheUIThread()
    {
        _loop.Drain();
        var source = new TrackingCollection<string> { "a" };
        var view = new CollectionView(source);
        var raisedOn = -1;
        view.CollectionChanged += (_, _) => raisedOn = Environment.CurrentManagedThreadId;

        OnAnotherThread(() => source.Add("b"));

        Assert.That(view, Is.EqualTo(new[] { "a" }), "nothing changes under the UI thread");
        Assert.That(raisedOn, Is.EqualTo(-1));

        _loop.Drain();

        Assert.That(view, Is.EqualTo(new[] { "a", "b" }));
        Assert.That(raisedOn, Is.EqualTo(Environment.CurrentManagedThreadId));
    }

    [Test]
    public void ManyChangesOnAnotherThread_AreTakenInTheirOrder_ThroughTheFilter()
    {
        _loop.Drain();
        var source = new TrackingCollection<int>();
        var view = new CollectionView(source) { Filter = item => (int)item % 3 != 0 };

        OnAnotherThread(() =>
        {
            for (var i = 0; i < 50; i++) source.Add(i);
            for (var i = 0; i < 20; i++) source.RemoveAt(i);
            source.Move(0, 10);
            source[5] = 100;
        });
        _loop.Drain();

        Assert.That(view, Is.EqualTo(source.Where(item => item % 3 != 0).Cast<object>()));
    }

    // Filtered again while a change waits - a search typed while the world adds an entity - the source is read as it is
    // now, the change among it: the change that waited is not taken a second time.
    [Test]
    public void AViewRefreshedWhileAChangeWaits_ShowsTheItemOnce()
    {
        _loop.Drain();
        var source = new TrackingCollection<string> { "a" };
        var view = new CollectionView(source);

        OnAnotherThread(() => source.Add("b"));
        view.Refresh();
        _loop.Drain();

        Assert.That(view, Is.EqualTo(new[] { "a", "b" }));
    }

    // A list shown through the view gets the change from the view on the UI thread and so takes it at once.
    [Test]
    public void AListShowingTheView_GetsTheItemOnTheUIThread()
    {
        _loop.Drain();
        var source = new TrackingCollection<string> { "a" };
        var list = new ItemsControl { ItemsSource = new CollectionView(source) };

        OnAnotherThread(() => source.Add("b"));
        _loop.Drain();

        Assert.That(list.Items, Is.EqualTo(new[] { "a", "b" }));
    }

    // A view set over a source on another thread - built off the loop - lives on the loop then: a change from the loop's
    // thread is taken at once.
    [Test]
    public void AViewMadeOffTheLoop_TakesTheLoopsChangesAtOnce()
    {
        var source = new TrackingCollection<string> { "a" };
        CollectionView view = null;
        OnAnotherThread(() => view = new CollectionView(source));
        _loop.Drain();

        source.Add("b");

        Assert.That(view, Is.EqualTo(new[] { "a", "b" }));
    }

    // A view let go of its source drops what waits from it.
    [Test]
    public void AChangeWaitingWhenTheSourceIsReplaced_IsDropped()
    {
        _loop.Drain();
        var first = new TrackingCollection<string> { "a" };
        var view = new CollectionView(first);

        OnAnotherThread(() => first.Add("b"));
        view.Source = new[] { "x" };
        _loop.Drain();

        Assert.That(view, Is.EqualTo(new[] { "x" }));
    }

    // A source that makes and announces its changes under its SyncRoot - the engine's TrackingCollection - is read under
    // that lock, so it is never seen halfway through a change.
    [Test]
    public void ASourceWithALock_IsReadUnderIt()
    {
        var source = new CollectionWithALock { "a", "b" };

        var view = new CollectionView(source) { Filter = item => (string)item != "a" };

        Assert.That(view, Is.EqualTo(new[] { "b" }));
        Assert.That(source.ReadOutsideTheLock, Is.False);
    }

    // Only the reading is done under it: the view is told after, so the source's thread never waits on a list.
    [Test]
    public void AViewGivenASourceWithALock_TellsItsItemsAfterLettingItGo()
    {
        var source = new CollectionWithALock { "a" };
        var view = new CollectionView();
        var toldUnderTheLock = false;
        view.CollectionChanged += (_, _) => toldUnderTheLock |= Monitor.IsEntered(source.SyncRoot);

        view.Source = source;

        Assert.That(view, Is.EqualTo(new[] { "a" }));
        Assert.That(toldUnderTheLock, Is.False);
    }

    // A view-model adds an item and chooses it in one breath on another thread, while the list shows it through a view:
    // the choice waits for its item to come through the view, instead of being cleared.
    [Test]
    public void AnItemAddedAndChosenOnAnotherThread_IsChosenWhenItComesThroughTheView()
    {
        _loop.Drain();
        var source = new TrackingCollection<string> { "a" };
        var list = new DropDown { ItemsSource = new CollectionView(source) };

        OnAnotherThread(() =>
        {
            source.Add("b");
            list.SelectedItem = "b";
        });
        _loop.Drain();

        Assert.That(list.SelectedItem, Is.EqualTo("b"));
        Assert.That(list.SelectedIndex, Is.EqualTo(1));
    }
}
