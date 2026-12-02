using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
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
    private sealed class Node
    {
        public Node(string name, Node parent = null)
        {
            Name = name;
            parent?.Children.Add(this);
        }

        public string Name { get; }
        public Counted Children { get; } = [];
        public override string ToString() => Name;
    }

    // Children telling how many follow them.
    private sealed class Counted : ObservableCollection<Node>
    {
        public int Followers { get; private set; }

        public override event NotifyCollectionChangedEventHandler CollectionChanged
        {
            add { base.CollectionChanged += value; Followers++; }
            remove { base.CollectionChanged -= value; Followers--; }
        }
    }

    private static Predicate<object> NamedWith(params string[] names) => node => names.Contains(((Node)node).Name);

    private static TreeFlattener Flattener(Predicate<object> filter, params Node[] roots)
    {
        var flattener = new TreeFlattener(node => ((Node)node).Children, filter: filter);
        flattener.SetRoots(roots);
        return flattener;
    }

    private static string[] Shown(TreeFlattener flattener) =>
        flattener.Rows.Select(row => ((Node)row.Node).Name).ToArray();

    [Test]
    public void ATreeWithAFilter_ShowsOnlyTheRootsItPasses_AndAllWithoutIt()
    {
        var day = new Node("day");
        var night = new Node("night");
        var tree = new TreeView
        {
            ItemTemplate = new HierarchicalDataTemplate(() => new TemplateResult { RootComponent = new Border() })
            {
                ItemsSource = new Binding(nameof(Node.Children))
            },
            ItemsSource = new ObservableCollection<Node> { day, night },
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
        var scene = new Node("scene");
        new Node("light", scene);
        new Node("sky", scene);
        var flattener = Flattener(NamedWith("scene", "sky"), scene);

        flattener.Expand(flattener.Rows[0]);

        Assert.That(Shown(flattener), Is.EqualTo(new[] { "scene", "sky" }));
    }

    // A node none of whose children pass has nothing to open.
    [Test]
    public void ANodeWithNoChildPassed_HasNoExpander()
    {
        var scene = new Node("scene");
        new Node("light", scene);
        var flattener = Flattener(NamedWith("scene"), scene);

        Assert.That(flattener.Rows[0].HasChildren, Is.False);
    }

    [Test]
    public void AChildAddedToAnOpenBranch_IsShownWhenTheFilterPassesIt()
    {
        var scene = new Node("scene");
        new Node("sky", scene);
        var flattener = Flattener(NamedWith("scene", "sky", "night"), scene);
        flattener.Expand(flattener.Rows[0]);

        new Node("light", scene);
        new Node("night", scene);

        Assert.That(Shown(flattener), Is.EqualTo(new[] { "scene", "sky", "night" }));
    }

    // The branch's view lets go of its children when the branch closes: nothing is left following them.
    [Test]
    public void ABranchClosed_LeavesItsChildrenUnfollowed()
    {
        var scene = new Node("scene");
        new Node("sky", scene);
        var flattener = Flattener(NamedWith("scene", "sky"), scene);
        var row = flattener.Rows[0];

        flattener.Expand(row);
        var whileOpen = scene.Children.Followers;
        flattener.Collapse(row);

        Assert.Multiple(() =>
        {
            Assert.That(whileOpen, Is.GreaterThan(0));
            Assert.That(scene.Children.Followers, Is.Zero);
        });
    }

    // A search typed letter by letter: a branch opened by hand stays open through each filter, and through none.
    [Test]
    public void AnotherFilter_KeepsTheOpenBranchesOpen()
    {
        var scene = new Node("scene");
        new Node("sky", scene);
        new Node("light", scene);
        var flattener = Flattener(null, scene);
        flattener.Expand(flattener.Rows[0]);

        flattener.SetFilter(NamedWith("scene", "sky"));
        var searched = Shown(flattener);
        flattener.SetFilter(null);

        Assert.Multiple(() =>
        {
            Assert.That(searched, Is.EqualTo(new[] { "scene", "sky" }));
            Assert.That(Shown(flattener), Is.EqualTo(new[] { "scene", "sky", "light" }));
        });
    }

    // The chosen node hidden by a search is still the chosen one, and its row is chosen again when the search clears.
    [Test]
    public void AChosenNodeTheFilterHides_StaysChosen()
    {
        var day = new Node("day");
        var night = new Node("night");
        var tree = new TreeView
        {
            ItemTemplate = new HierarchicalDataTemplate(() => new TemplateResult { RootComponent = new Border() })
            {
                ItemsSource = new Binding(nameof(Node.Children))
            },
            ItemsSource = new ObservableCollection<Node> { day, night }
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
        var scene = new Node("scene");
        var sky = new Node("sky", scene);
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
        LoopSignal.Drain();
        var scene = new Node("scene");
        new Node("sky", scene);
        var flattener = Flattener(NamedWith("scene", "sky"), scene);
        flattener.Expand(flattener.Rows[0]);

        Task.Run(() =>
        {
            new Node("light", scene);
            new Node("sky", scene);
        }).Wait();
        var beforeTheFrame = Shown(flattener);
        LoopSignal.Drain();

        Assert.Multiple(() =>
        {
            Assert.That(beforeTheFrame, Is.EqualTo(new[] { "scene", "sky" }), "nothing changes under the UI thread");
            Assert.That(Shown(flattener), Is.EqualTo(new[] { "scene", "sky", "sky" }));
        });
    }
}
