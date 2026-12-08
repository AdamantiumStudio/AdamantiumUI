using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Adamantium.UI.Controls;
using Node = Adamantium.UITests.TrackedTreeNode;
using Adamantium.UI.Core;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A row's expander follows its children while the row is shut: a node that gains its first child - from the
/// tree's thread or another, as a game's world adds entities under an entity shown - gets its expander, and one that
/// loses its last loses it. A row no longer shown is no longer followed.</summary>
[TestFixture]
public class TreeExpanderFollowsChildrenTests
{
    private TestLoop _loop;

    [SetUp]
    public void BeOnALoop() => _loop = new TestLoop();

    [TearDown]
    public void LeaveTheLoop() => _loop.Dispose();

    private static void OnAnotherThread(Action change) => Task.Run(change).Wait();

    private static TreeFlattener Flatten(Node root, List<TreeRow> reread)
    {
        var flattener = new TreeFlattener(node => ((Node)node).Children);
        flattener.RowReread += reread.Add;
        flattener.SetRoots(new[] { root });
        return flattener;
    }

    [Test]
    public void AShutRowGainingItsFirstChild_GetsItsExpander()
    {
        _loop.Drain();
        var root = new Node();
        var reread = new List<TreeRow>();
        var flattener = Flatten(root, reread);
        var row = flattener.Rows[0];

        root.Children.Add(new Node());

        Assert.Multiple(() =>
        {
            Assert.That(row.HasChildren, Is.True);
            Assert.That(row.IsExpanded, Is.False, "still shut");
            Assert.That(flattener.Rows, Has.Count.EqualTo(1), "its child not shown while it is shut");
            Assert.That(reread, Is.EqualTo(new[] { row }), "its container told");
        });
    }

    [Test]
    public void AShutRowGainingAChildOnAnotherThread_GetsItsExpanderOnTheTreesThread()
    {
        _loop.Drain();
        var root = new Node();
        var reread = new List<TreeRow>();
        var flattener = Flatten(root, reread);
        var row = flattener.Rows[0];

        OnAnotherThread(() => root.Children.Add(new Node()));
        var before = row.HasChildren;
        _loop.Drain();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.False, "not until the tree's thread takes the change");
            Assert.That(row.HasChildren, Is.True);
            Assert.That(reread, Is.EqualTo(new[] { row }));
        });
    }

    [Test]
    public void AShutRowLosingItsLastChild_LosesItsExpander()
    {
        _loop.Drain();
        var root = new Node();
        var child = new Node();
        root.Children.Add(child);
        var reread = new List<TreeRow>();
        var flattener = Flatten(root, reread);
        var row = flattener.Rows[0];

        root.Children.Remove(child);

        Assert.Multiple(() =>
        {
            Assert.That(row.HasChildren, Is.False);
            Assert.That(reread, Is.EqualTo(new[] { row }));
        });
    }

    [Test]
    public void ARowNoLongerShown_IsNoLongerFollowed()
    {
        _loop.Drain();
        var root = new Node();
        var child = new Node();
        root.Children.Add(child);
        var reread = new List<TreeRow>();
        var flattener = Flatten(root, reread);
        var rootRow = flattener.Rows[0];
        flattener.Expand(rootRow);
        var childRow = flattener.Rows[1];
        flattener.Collapse(rootRow);

        child.Children.Add(new Node());

        Assert.Multiple(() =>
        {
            Assert.That(childRow.HasChildren, Is.False, "the row went with its branch");
            Assert.That(reread, Is.Empty);
        });
    }

    [Test]
    public void AShownChildGainingItsFirstChild_GetsItsExpander_AndOpensWithIt()
    {
        _loop.Drain();
        var root = new Node();
        var child = new Node();
        root.Children.Add(child);
        var reread = new List<TreeRow>();
        var flattener = Flatten(root, reread);
        flattener.Expand(flattener.Rows[0]);
        var childRow = flattener.Rows[1];

        child.Children.Add(new Node());
        flattener.Expand(childRow);

        Assert.Multiple(() =>
        {
            Assert.That(childRow.HasChildren, Is.True);
            Assert.That(flattener.Rows, Has.Count.EqualTo(3));
        });
    }
}
