using System;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A root has to be able to SETTLE. Anything that leaves a queue permanently non-empty costs a layout pass
/// every frame for the life of the window - and, because a theme swap waits for every window to settle before it takes
/// the busy overlay down, one such root leaves the loading indicator up forever.</summary>
[TestFixture]
public class LayoutDetachedNodeSettleTests
{
    // The state that occurs whenever a template is rebuilt, a popup closes or a container is recycled: the node was
    // queued for arrange while it was still ours, and left the tree before the pass reached it. Its measure
    // invalidation then resolves to whatever root owns it NOW, so this manager can never make it measure-valid.
    [Test]
    public void ARootStillSettlesWhenAQueuedNodeLeavesItsTree()
    {
        var root = new Grid();
        var child = new Border();
        root.Children.Add(child);

        var manager = LayoutManager.For(root);
        ((IMeasurableComponent)root).Measure(new Size<double>(200, 200));
        ((IMeasurableComponent)root).Arrange(new Rect(0, 0, 200, 200));
        manager.ExecuteLayoutPass();
        Assert.That(manager.IsSettled, Is.True, "precondition: a quiet tree owes nothing");

        ((IMeasurableComponent)child).InvalidateArrange();
        root.Children.Remove(child);
        ((IMeasurableComponent)child).InvalidateMeasure();

        manager.ExecuteLayoutPass();

        Assert.That(manager.IsSettled, Is.True,
            "a node that left the tree must leave the queue - re-queueing it spins the pass forever");
    }

    // A node under a COLLAPSED ancestor - the template of a hidden ribbon tab header: it is queued for arrange, but its
    // measure is invalid and nothing here will measure it while the ancestor is collapsed. Re-queueing it spun every
    // pass to the iteration limit for as long as the window lived; showing the ancestor lays it out.
    [Test]
    public void ARootStillSettlesWhenAQueuedNodeSitsUnderACollapsedAncestor()
    {
        var root = new Grid();
        var hidden = new Border { Visibility = Visibility.Collapsed };
        var child = new Border();
        hidden.Child = child;
        root.Children.Add(hidden);

        var manager = LayoutManager.For(root);
        ((IMeasurableComponent)root).Measure(new Size<double>(200, 200));
        ((IMeasurableComponent)root).Arrange(new Rect(0, 0, 200, 200));
        manager.ExecuteLayoutPass();
        Assert.That(((IMeasurableComponent)child).IsMeasureValid, Is.False, "precondition: a collapsed subtree is not measured");

        manager.InvalidateArrange(child);
        manager.ExecuteLayoutPass();

        Assert.That(manager.IsSettled, Is.True, "a node nobody here will measure must leave the arrange queue");
    }

    // The ordinary case the re-queue exists for must keep working: a node still in the tree whose measure was dirtied
    // after its arrange was queued is measured and arranged in the same pass.
    [Test]
    public void ANodeStillInTheTreeIsStillMeasuredAndArranged()
    {
        var root = new Grid();
        var child = new Border();
        root.Children.Add(child);

        var manager = LayoutManager.For(root);
        ((IMeasurableComponent)root).Measure(new Size<double>(200, 200));
        ((IMeasurableComponent)root).Arrange(new Rect(0, 0, 200, 200));
        manager.ExecuteLayoutPass();

        ((IMeasurableComponent)child).InvalidateMeasure();

        manager.ExecuteLayoutPass();

        Assert.Multiple(() =>
        {
            Assert.That(((IMeasurableComponent)child).IsMeasureValid, Is.True);
            Assert.That(((IMeasurableComponent)child).IsArrangeValid, Is.True);
            Assert.That(manager.IsSettled, Is.True);
        });
    }

    // A template is built parentless, so what is invalidated while it is built queues in a manager of its own. Once the
    // template joins a tree, that manager is never run again - the work has to move to the tree it joined.
    [Test]
    public void ASubtreeBuiltOffTheTree_HandsItsQueuedWorkToTheTreeItJoins()
    {
        var root = new Grid();
        var manager = LayoutManager.For(root);
        ((IMeasurableComponent)root).Measure(new Size<double>(200, 200));
        ((IMeasurableComponent)root).Arrange(new Rect(0, 0, 200, 200));
        manager.ExecuteLayoutPass();

        var part = new Grid();
        var child = new Border();
        part.Children.Add(child);
        ((IMeasurableComponent)part).Measure(new Size<double>(100, 100));
        ((IMeasurableComponent)part).Arrange(new Rect(0, 0, 100, 100));
        var partManager = LayoutManager.For(part);
        partManager.ExecuteLayoutPass();
        ((IMeasurableComponent)child).InvalidateMeasure();
        Assume.That(partManager.QueuedCounts().Measure, Is.GreaterThan(0), "precondition: the work waits in the part's own manager");

        root.Children.Add(part);
        manager.ExecuteLayoutPass();

        Assert.Multiple(() =>
        {
            Assert.That(partManager.QueuedCounts(), Is.EqualTo((0, 0, 0, 0, 0, 0)), "nothing waits in a manager nobody runs");
            Assert.That(((IMeasurableComponent)child).IsMeasureValid, Is.True, "the tree it joined did the work");
            Assert.That(manager.IsSettled, Is.True);
        });
    }

    // The leak a theme swap showed: the part's manager held what it queued for as long as the part lived, so a node later
    // dropped from the part - an old template's chrome - stayed reachable with everything under it.
    [Test]
    public void ANodeDroppedAfterItsSubtreeJoinedATree_IsNotHeldByTheManagerItWasQueuedIn()
    {
        var root = new Grid();
        var manager = LayoutManager.For(root);
        ((IMeasurableComponent)root).Measure(new Size<double>(200, 200));
        ((IMeasurableComponent)root).Arrange(new Rect(0, 0, 200, 200));
        manager.ExecuteLayoutPass();

        var part = new Grid();
        var dropped = QueueAChild(part);
        Assume.That(LayoutManager.For(part).QueuedCounts().Measure, Is.GreaterThan(0),
            "precondition: the child waits in the part's own manager");
        root.Children.Add(part);
        manager.ExecuteLayoutPass();
        part.Children.Clear();
        manager.ExecuteLayoutPass();
        root.Dispatcher?.Loop.RenderMarks.Clear();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.That(dropped.IsAlive, Is.False, "a node that left the tree is not held by a layout queue");
        GC.KeepAlive(part);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference QueueAChild(Grid part)
    {
        var child = new Border();
        part.Children.Add(child);
        ((IMeasurableComponent)part).Measure(new Size<double>(100, 100));
        ((IMeasurableComponent)part).Arrange(new Rect(0, 0, 100, 100));
        LayoutManager.For(part).ExecuteLayoutPass();
        ((IMeasurableComponent)child).InvalidateMeasure();
        return new WeakReference(child);
    }
}
