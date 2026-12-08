using System;
using System.Linq;
using System.Threading.Tasks;
using Adamantium.Core.Collections;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Templates;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A TREE SHOWS WHAT ITS FILTER PASSES, AT EVERY LEVEL: a search over a scene's entities keeps the ones it finds
/// and their parents, follows the branches as they change, and shows the whole tree again when it is cleared.</summary>
[TestFixture]
public class TreeViewFilterTests
{
    private TestLoop _loop;

    [SetUp]
    public void BeOnALoop() => _loop = new TestLoop();

    [TearDown]
    public void LeaveTheLoop() => _loop.Dispose();

    private static Predicate<object> NamedWith(params string[] names) =>
        node => names.Contains(((SearchedNode)node).Name);

    private static TreeFlattener Flattener(Predicate<object> filter, params SearchedNode[] roots)
    {
        var flattener = new TreeFlattener(node => ((SearchedNode)node).Children, filter: filter);
        flattener.SetRoots(roots);
        return flattener;
    }

    private static string[] Shown(TreeFlattener flattener) =>
        flattener.Rows.Select(row => ((SearchedNode)row.Node).Name).ToArray();

    [Test]
    public void ATreeWithAFilter_ShowsOnlyTheRootsItPasses_AndAllWithoutIt()
    {
        var day = new SearchedNode("day");
        var night = new SearchedNode("night");
        var tree = new TreeView
        {
            ItemTemplate = new HierarchicalDataTemplate(() => new TemplateResult { RootComponent = new Border() })
            {
                ItemsSource = new Binding(nameof(SearchedNode.Children))
            },
            ItemsSource = new TrackingCollection<SearchedNode> { day, night },
            Filter = NamedWith("night")
        };

        var filtered = tree.Items.Cast<TreeRow>().Select(row => row.Node).ToArray();
        tree.Filter = null;

        Assert.Multiple(() =>
        {
            Assert.That(filtered, Is.EqualTo(new[] { night }));
            Assert.That(tree.Items.Cast<TreeRow>().Select(row => row.Node), Is.EqualTo(new[] { day, night }));
        });
    }

    [Test]
    public void AnOpenBranch_ShowsTheChildrenTheFilterPasses()
    {
        var scene = new SearchedNode("scene");
        new SearchedNode("light", scene);
        new SearchedNode("sky", scene);
        var flattener = Flattener(NamedWith("scene", "sky"), scene);

        flattener.Expand(flattener.Rows[0]);

        Assert.That(Shown(flattener), Is.EqualTo(new[] { "scene", "sky" }));
    }

    // A node none of whose children pass has nothing to open.
    [Test]
    public void ANodeWithNoChildPassed_HasNoExpander()
    {
        var scene = new SearchedNode("scene");
        new SearchedNode("light", scene);
        var flattener = Flattener(NamedWith("scene"), scene);

        Assert.That(flattener.Rows[0].HasChildren, Is.False);
    }

    [Test]
    public void AChildAddedToAnOpenBranch_IsShownWhenTheFilterPassesIt()
    {
        var scene = new SearchedNode("scene");
        new SearchedNode("sky", scene);
        var flattener = Flattener(NamedWith("scene", "sky", "night"), scene);
        flattener.Expand(flattener.Rows[0]);

        new SearchedNode("light", scene);
        new SearchedNode("night", scene);

        Assert.That(Shown(flattener), Is.EqualTo(new[] { "scene", "sky", "night" }));
    }

    // The branch's view lets go of its children when the branch closes: only the row's expander is left following them.
    [Test]
    public void ABranchClosed_LeavesItsChildrenFollowedForItsExpanderAlone()
    {
        var scene = new SearchedNode("scene");
        new SearchedNode("sky", scene);
        var flattener = Flattener(NamedWith("scene", "sky"), scene);
        var row = flattener.Rows[0];

        flattener.Expand(row);
        var whileOpen = scene.Children.Followers;
        flattener.Collapse(row);

        Assert.Multiple(() =>
        {
            Assert.That(whileOpen, Is.GreaterThan(1), "the branch's view and the expander");
            Assert.That(scene.Children.Followers, Is.EqualTo(1), "the expander alone");
        });
    }

    // A search finds what lies in closed branches: they open while it lasts, and close again when it is cleared, the
    // branches opened by hand before it staying open.
    [Test]
    public void AFilter_OpensTheBranchesToWhatItPasses_AndTakenOff_ClosesThemAgain()
    {
        var scene = new SearchedNode("scene");
        var group = new SearchedNode("group", scene);
        new SearchedNode("sky", group);
        new SearchedNode("light", scene);
        var flattener = Flattener(null, scene);
        flattener.Expand(flattener.Rows[0]);

        flattener.SetFilter(NamedWith("scene", "group", "sky"));
        var searched = Shown(flattener);
        flattener.SetFilter(NamedWith("scene", "group"));
        var narrowed = Shown(flattener);
        flattener.SetFilter(null);

        Assert.Multiple(() =>
        {
            Assert.That(searched, Is.EqualTo(new[] { "scene", "group", "sky" }));
            Assert.That(narrowed, Is.EqualTo(new[] { "scene", "group" }));
            Assert.That(Shown(flattener), Is.EqualTo(new[] { "scene", "group", "light" }), "as before the search");
        });
    }

    // The chosen node hidden by a search is still the chosen one, and its row is chosen again when the search clears.
    [Test]
    public void AChosenNodeTheFilterHides_StaysChosen()
    {
        var day = new SearchedNode("day");
        var night = new SearchedNode("night");
        var tree = new TreeView
        {
            ItemTemplate = new HierarchicalDataTemplate(() => new TemplateResult { RootComponent = new Border() })
            {
                ItemsSource = new Binding(nameof(SearchedNode.Children))
            },
            ItemsSource = new TrackingCollection<SearchedNode> { day, night }
        };
        tree.SelectedItem = day;

        tree.Filter = NamedWith("night");
        var whileHidden = tree.SelectedItem;
        tree.Filter = null;

        Assert.Multiple(() =>
        {
            Assert.That(whileHidden, Is.SameAs(day));
            Assert.That(tree.SelectedItem, Is.SameAs(day));
            Assert.That(((TreeRow)tree.Items[0]).IsSelected, Is.True);
        });
    }

    // An open branch whose last shown child goes has nothing to open any more; one coming back brings the expander back.
    [Test]
    public void AnOpenBranchLosingItsLastChild_LosesItsExpander_AndGainingOne_GetsItBack()
    {
        var scene = new SearchedNode("scene");
        var sky = new SearchedNode("sky", scene);
        var flattener = Flattener(null, scene);
        var row = flattener.Rows[0];
        flattener.Expand(row);

        scene.Children.Remove(sky);
        var afterTheLast = row.HasChildren;
        scene.Children.Add(sky);

        Assert.Multiple(() =>
        {
            Assert.That(afterTheLast, Is.False);
            Assert.That(row.HasChildren, Is.True);
            Assert.That(Shown(flattener), Is.EqualTo(new[] { "scene", "sky" }));
        });
    }

    // A game world adds its entities on its own thread: the one passed comes to the tree on the UI thread.
    [Test]
    public void AChildAddedOnAnotherThread_ComesThroughTheFilterOnTheUIThread()
    {
        _loop.Drain();
        var scene = new SearchedNode("scene");
        new SearchedNode("sky", scene);
        var flattener = Flattener(NamedWith("scene", "sky"), scene);
        flattener.Expand(flattener.Rows[0]);

        Task.Run(() =>
        {
            new SearchedNode("light", scene);
            new SearchedNode("sky", scene);
        }).Wait();
        var beforeTheFrame = Shown(flattener);
        _loop.Drain();

        Assert.Multiple(() =>
        {
            Assert.That(beforeTheFrame, Is.EqualTo(new[] { "scene", "sky" }), "nothing changes under the UI thread");
            Assert.That(Shown(flattener), Is.EqualTo(new[] { "scene", "sky", "sky" }));
        });
    }
}
