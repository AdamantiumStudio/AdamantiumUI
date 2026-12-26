using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Templates;
using NUnit.Framework;

namespace Adamantium.UITests;

// TreeFlattener's flat row projection (flatten, expand splice, collapse, live child changes) and TreeView.Items wiring;
// realization is covered by VirtualizingStackPanelRealizesOnlyVisibleWindow.
[TestFixture]
public class TreeViewVirtualizationTests
{
    private sealed class Node
    {
        public Node(string name, params Node[] children)
        {
            Name = name;
            Children = new ObservableCollection<Node>(children);
        }

        public string Name { get; }
        public ObservableCollection<Node> Children { get; }
        public bool Expanded { get; set; }   // persisted expansion (like a view-model's IsExpanded)
        public bool Selected { get; set; }   // persisted selection (like a view-model's IsSelected)
        public override string ToString() => Name;
    }

    private static TreeFlattener Flatten(out ObservableCollection<Node> roots, params Node[] rootNodes)
    {
        roots = new ObservableCollection<Node>(rootNodes);
        var flattener = new TreeFlattener(o => (o as Node)?.Children);
        flattener.SetRoots(roots);
        return flattener;
    }

    private static string[] Names(TreeFlattener f) => f.Rows.Select(r => ((Node)r.Node).Name).ToArray();
    private static int[] Depths(TreeFlattener f) => f.Rows.Select(r => r.Depth).ToArray();
    private static TreeRow Row(TreeFlattener f, string name) => f.Rows.First(r => ((Node)r.Node).Name == name);

    [Test]
    public void RootsFlattenCollapsed()
    {
        var f = Flatten(out _, new Node("a", new Node("a1")), new Node("b"));
        Assert.Multiple(() =>
        {
            Assert.That(Names(f), Is.EqualTo(new[] { "a", "b" }));
            Assert.That(Depths(f), Is.EqualTo(new[] { 0, 0 }));
            Assert.That(Row(f, "a").HasChildren, Is.True, "a has a child -> expandable");
            Assert.That(Row(f, "b").HasChildren, Is.False, "b is a leaf");
        });
    }

    [Test]
    public void ExpandSplicesChildrenAtDepth()
    {
        var f = Flatten(out _, new Node("a", new Node("c"), new Node("d")), new Node("b"));
        f.Expand(Row(f, "a"));
        Assert.Multiple(() =>
        {
            Assert.That(Names(f), Is.EqualTo(new[] { "a", "c", "d", "b" }), "children spliced right after their parent");
            Assert.That(Depths(f), Is.EqualTo(new[] { 0, 1, 1, 0 }), "children one level deeper");
        });
    }

    [Test]
    public void CollapseRemovesWholeVisibleSubtree()
    {
        var f = Flatten(out _, new Node("a", new Node("c", new Node("e")), new Node("d")), new Node("b"));
        f.Expand(Row(f, "a"));
        f.Expand(Row(f, "c"));
        Assert.That(Names(f), Is.EqualTo(new[] { "a", "c", "e", "d", "b" }), "nested expand shows the grandchild");
        f.Collapse(Row(f, "a"));
        Assert.That(Names(f), Is.EqualTo(new[] { "a", "b" }), "collapsing a drops c, e and d - the whole subtree");
    }

    [Test]
    public void ExpandRaisesOneRangeAddNotNPerItem()
    {
        var kids = Enumerable.Range(0, 50).Select(i => new Node("n" + i)).ToArray();
        var f = Flatten(out _, new Node("a", kids));
        var adds = 0;
        NotifyCollectionChangedEventArgs last = null;
        ((INotifyCollectionChanged)f.Rows).CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Add) { adds++; last = e; }
        };
        f.Expand(Row(f, "a"));
        Assert.Multiple(() =>
        {
            Assert.That(adds, Is.EqualTo(1), "one range Add for the whole child run, not 50 - the O(viewport) path");
            Assert.That(last.NewItems.Count, Is.EqualTo(50));
            Assert.That(last.NewStartingIndex, Is.EqualTo(1), "inserted right after the parent row");
        });
    }

    [Test]
    public void LazilyAddedChildReconcilesIntoExpandedBranch()
    {
        var a = new Node("a", new Node("c"));
        var f = Flatten(out _, a);
        f.Expand(Row(f, "a"));
        Assert.That(Names(f), Is.EqualTo(new[] { "a", "c" }));

        a.Children.Add(new Node("x"));   // a directory loading a new child AFTER expand -> observed and spliced in
        Assert.That(Names(f), Is.EqualTo(new[] { "a", "c", "x" }));
    }

    [Test]
    public void AChildAddedOpen_ComesWithItsOpenSubtree_AndItsChildrenAreFollowed()
    {
        var a = new Node("a", new Node("c")) { Expanded = true };
        var f = new TreeFlattener(o => (o as Node)?.Children, o => (o as Node)?.Expanded ?? false);
        f.SetRoots(new ObservableCollection<Node>([a]));
        var x = new Node("x", new Node("x1")) { Expanded = true };

        a.Children.Add(x);   // a branch read again: its new row comes already open
        Assert.Multiple(() =>
        {
            Assert.That(Names(f), Is.EqualTo(new[] { "a", "c", "x", "x1" }));
            Assert.That(Depths(f), Is.EqualTo(new[] { 0, 1, 1, 2 }));
            Assert.That(Row(f, "x").IsExpanded, Is.True);
        });

        x.Children.RemoveAt(0);
        x.Children.Add(new Node("x2"));
        Assert.That(Names(f), Is.EqualTo(new[] { "a", "c", "x", "x2" }), "the open row's children are followed");
    }

    [Test]
    public void ARecordAdded_ComesWithItsDetailsPanel()
    {
        var a = new Node("a") { Expanded = true };
        var f = new TreeFlattener(o => (o as Node)?.Children, detailsOf: o => o is Node { Name: "x" } ? new Node("x details") : null);
        var roots = new ObservableCollection<Node>([a]);
        f.SetRoots(roots);

        roots.Add(new Node("x"));
        Assert.Multiple(() =>
        {
            Assert.That(Names(f), Is.EqualTo(new[] { "a", "x", "x details" }));
            Assert.That(f.Rows[2].IsDetails, Is.True);
        });
    }

    [Test]
    public void RemovingChildDropsItsRowAndSubtree()
    {
        var c = new Node("c", new Node("e"));
        var a = new Node("a", c, new Node("d"));
        var f = Flatten(out _, a);
        f.Expand(Row(f, "a"));
        f.Expand(Row(f, "c"));
        Assert.That(Names(f), Is.EqualTo(new[] { "a", "c", "e", "d" }));

        a.Children.Remove(c);   // c (and its shown child e) leave the flat list; sibling d stays
        Assert.That(Names(f), Is.EqualTo(new[] { "a", "d" }));
    }

    [Test]
    public void CollapsedBranchIsNotObserved()
    {
        var a = new Node("a", new Node("c"));
        var f = Flatten(out _, a);
        // a is collapsed: we only observe expanded branches, so a change to its children must not touch the flat list.
        a.Children.Add(new Node("x"));
        Assert.That(Names(f), Is.EqualTo(new[] { "a" }));
    }

    [Test]
    public void RootsCollectionChangesAreReflected()
    {
        var f = Flatten(out var roots, new Node("a"), new Node("b"));
        roots.Add(new Node("c"));
        Assert.That(Names(f), Is.EqualTo(new[] { "a", "b", "c" }), "a new root appears");

        roots.Clear();
        roots.Add(new Node("z"));
        Assert.That(Names(f), Is.EqualTo(new[] { "z" }), "a reset + add re-roots the tree");
    }

    [Test]
    public void BuildRestoresExpandedNodesSubtree()
    {
        var a = new Node("a", new Node("c"), new Node("d")) { Expanded = true };   // a was left expanded
        var roots = new ObservableCollection<Node>([a, new Node("b")]);
        var f = new TreeFlattener(o => (o as Node)?.Children, o => (o as Node)?.Expanded ?? false);
        f.SetRoots(roots);   // a rebuild (e.g. a recreated view over a persisted VM) restores a's open subtree
        Assert.Multiple(() =>
        {
            Assert.That(Names(f), Is.EqualTo(new[] { "a", "c", "d", "b" }));
            Assert.That(Row(f, "a").IsExpanded, Is.True);
        });
    }

    [Test]
    public void BuildRestoresNestedExpansionRecursively()
    {
        var c = new Node("c", new Node("e")) { Expanded = true };
        var a = new Node("a", c) { Expanded = true };
        var f = new TreeFlattener(o => (o as Node)?.Children, o => (o as Node)?.Expanded ?? false);
        f.SetRoots(new ObservableCollection<Node>([a]));
        Assert.Multiple(() =>
        {
            Assert.That(Names(f), Is.EqualTo(new[] { "a", "c", "e" }), "both levels restored open");
            Assert.That(Depths(f), Is.EqualTo(new[] { 0, 1, 2 }));
        });
    }

    [Test]
    public void BuildRestoresSelectedRows()
    {
        var c = new Node("c") { Selected = true };
        var a = new Node("a", c, new Node("d")) { Expanded = true };
        var f = new TreeFlattener(o => (o as Node)?.Children, o => (o as Node)?.Expanded ?? false, o => (o as Node)?.Selected ?? false);
        f.SetRoots(new ObservableCollection<Node>([a]));   // rebuild restores c's selection from the node
        Assert.Multiple(() =>
        {
            Assert.That(Row(f, "c").IsSelected, Is.True);
            Assert.That(Row(f, "a").IsSelected, Is.False);
            Assert.That(Row(f, "d").IsSelected, Is.False);
        });
    }

    [Test]
    public void TreeViewProjectsFlatRowsIntoItems()
    {
        var roots = new ObservableCollection<Node>([new Node("a", new Node("c"), new Node("d"))]);
        var tree = new TreeView
        {
            ItemTemplate = new HierarchicalDataTemplate(() => new TemplateResult { RootComponent = new Border() })
            {
                ItemsSource = new Binding("Children")
            },
            ItemsSource = roots
        };
        // Items is pointed at the flat rows (not the raw roots): one collapsed root row to start.
        Assert.Multiple(() =>
        {
            Assert.That(tree.Items.Count, Is.EqualTo(1));
            Assert.That(tree.Items[0], Is.InstanceOf<TreeRow>());
            Assert.That(((TreeRow)tree.Items[0]).Node, Is.SameAs(roots[0]));
        });
    }

    // --- The tree's own keys ---------------------------------------------------------------------------------------
    // A tree is driven with four keys and they are all about the FLAT list of visible rows: down and up walk it, right
    // opens a branch (or steps into it), left folds it shut (or climbs to the parent). The tree claims them, the way a
    // list claims its own - otherwise the first press sends the focus off to whatever sits beside the tree.

    private static TreeView KeyboardTree(out ObservableCollection<Node> roots)
    {
        roots = new ObservableCollection<Node>([
            new Node("a", new Node("a1"), new Node("a2")),
            new Node("b")
        ]);

        return new TreeView
        {
            UIContext = TreeLoop.Context,
            ItemTemplate = new HierarchicalDataTemplate(() => new TemplateResult { RootComponent = new Border() })
            {
                ItemsSource = new Binding("Children")
            },
            ItemsSource = roots
        };
    }

    private sealed class WatchedRoots : ObservableCollection<Node>
    {
        public WatchedRoots(params Node[] nodes) : base(nodes)
        {
        }

        public int Listeners;

        public override event NotifyCollectionChangedEventHandler CollectionChanged
        {
            add
            {
                Listeners++;
                base.CollectionChanged += value;
            }
            remove
            {
                Listeners--;
                base.CollectionChanged -= value;
            }
        }
    }

    // The tree is thrown away with its page; the view-model's tree is not. Letting go of it must neither leave the
    // view-model listening for the tree nor fold or deselect the view-model's nodes on the way out.
    [Test]
    public void ADiscardedTree_LetsGoOfTheViewModel_AndLeavesItsStateAlone()
    {
        var a1 = new Node("a1") { Selected = true };
        var a = new Node("a", a1) { Expanded = true };
        var roots = new WatchedRoots(a, new Node("b"));
        var style = new Adamantium.UI.Core.Resources.Style
        {
            Selector = new Adamantium.UI.Core.Resources.StyleSelector { Types = { typeof(TreeViewItem) } }
        };
        style.Setters.Add(new Adamantium.UI.Core.Resources.Setter("IsExpanded", new Binding(nameof(Node.Expanded))));
        style.Setters.Add(new Adamantium.UI.Core.Resources.Setter("IsSelected", new Binding(nameof(Node.Selected))));
        var tree = new TreeView
        {
            ItemTemplate = new HierarchicalDataTemplate(() => new TemplateResult { RootComponent = new Border() })
            {
                ItemsSource = new Binding("Children")
            },
            ItemContainerStyle = style,
            ItemsSource = roots
        };
        Assume.That(Selected(tree), Is.EqualTo("a1"), "the tree restored the view-model's selection");
        Assume.That(roots.Listeners, Is.GreaterThan(0), "and follows its roots");

        Adamantium.UI.Core.DiscardedVisuals.Publish(tree);
        TreeLoop.Discards.Drain(int.MaxValue);

        Assert.Multiple(() =>
        {
            Assert.That(roots.Listeners, Is.Zero, "a discarded tree stops following the roots");
            Assert.That(a.Expanded, Is.True, "the branch stays open in the view-model");
            Assert.That(a1.Selected, Is.True, "the node stays selected in the view-model");
        });
    }

    private static void Press(TreeView tree, Key key) =>
        tree.RaiseEvent(new KeyEventArgs(TreeLoop.Context.Keyboard, key, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent
        });

    private static string Selected(TreeView tree) => (tree.SelectedItem as Node)?.Name;

    // What the panel does to a container it binds to a row.
    private static void Bind(TreeView tree, TreeViewItem container, int index)
    {
        tree.PrepareContainer(container, tree.Items[index]);
        tree.FollowKeyboard(container, index);
    }

    private static string[] VisibleRows(TreeView tree) =>
        tree.Items.Cast<TreeRow>().Select(r => ((Node)r.Node).Name).ToArray();

    [Test]
    public void DownWalksTheVisibleRows_AndTheFirstPressTakesTheFirstRow()
    {
        var tree = KeyboardTree(out _);

        Press(tree, Key.DownArrow);
        Assert.That(Selected(tree), Is.EqualTo("a"), "nothing was selected - the first press takes the first row");

        Press(tree, Key.DownArrow);
        Assert.That(Selected(tree), Is.EqualTo("b"), "...and the next one steps down the flat list");

        Press(tree, Key.DownArrow);
        Assert.That(Selected(tree), Is.EqualTo("b"), "at the end it stays put rather than leaving the tree");
    }

    [Test]
    public void RightOpensABranch_ThenStepsIntoIt()
    {
        var tree = KeyboardTree(out _);
        Press(tree, Key.DownArrow);   // on "a", which is collapsed

        Press(tree, Key.RightArrow);
        Assert.Multiple(() =>
        {
            Assert.That(VisibleRows(tree), Is.EqualTo(new[] { "a", "a1", "a2", "b" }), "the branch opened");
            Assert.That(Selected(tree), Is.EqualTo("a"), "and the row itself is still the one selected");
        });

        Press(tree, Key.RightArrow);
        Assert.That(Selected(tree), Is.EqualTo("a1"), "a second Right steps into the branch it just opened");
    }

    // A node whose children are loaded only as its branch opens - a debugger's value: told to have them, it shows as a
    // branch with none loaded, and takes them as they come once opened.
    private sealed class LoadedNode
    {
        private bool _isExpanded;

        public string Name { get; init; }

        public bool HasChildren { get; init; }

        public ObservableCollection<LoadedNode> Children { get; } = [];

        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                _isExpanded = value;
                if (value && Children.Count == 0)
                {
                    Children.Add(new LoadedNode { Name = Name + "-1" });
                    Children.Add(new LoadedNode { Name = Name + "-2" });
                }
            }
        }
    }

    [Test]
    public void ANodeSaidToHaveChildren_OpensAndTakesThemAsTheyAreLoaded()
    {
        var root = new LoadedNode { Name = "orbit", HasChildren = true };
        var style = new Adamantium.UI.Core.Resources.Style
        {
            Selector = new Adamantium.UI.Core.Resources.StyleSelector { Types = { typeof(TreeViewItem) } }
        };
        style.Setters.Add(new Adamantium.UI.Core.Resources.Setter("IsExpanded", new Binding(nameof(LoadedNode.IsExpanded))));
        var tree = new TreeView
        {
            HasChildrenPath = nameof(LoadedNode.HasChildren),
            ItemTemplate = new HierarchicalDataTemplate(() => new TemplateResult { RootComponent = new Border() })
            {
                ItemsSource = new Binding(nameof(LoadedNode.Children))
            },
            ItemContainerStyle = style,
            ItemsSource = new ObservableCollection<LoadedNode>([root, new LoadedNode { Name = "name" }])
        };
        string[] Rows() => tree.Items.Cast<TreeRow>().Select(row => ((LoadedNode)row.Node).Name).ToArray();
        var before = tree.Items.Cast<TreeRow>().Select(row => row.HasChildren).ToArray();

        Press(tree, Key.DownArrow);
        Press(tree, Key.RightArrow);

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo(new[] { true, false }), "the branch shows before its children are read");
            Assert.That(root.IsExpanded, Is.True, "opening it tells the node, which loads them");
            Assert.That(Rows(), Is.EqualTo(new[] { "orbit", "orbit-1", "orbit-2", "name" }));
        });
    }

    [Test]
    public void LeftFoldsTheBranch_AndFromALeafClimbsToItsParent()
    {
        var tree = KeyboardTree(out _);
        Press(tree, Key.DownArrow);    // "a"
        Press(tree, Key.RightArrow);   // open it
        Press(tree, Key.RightArrow);   // step to "a1"

        Press(tree, Key.LeftArrow);
        Assert.That(Selected(tree), Is.EqualTo("a"), "a leaf has nothing to fold, so Left climbs to its parent");

        Press(tree, Key.LeftArrow);
        Assert.Multiple(() =>
        {
            Assert.That(VisibleRows(tree), Is.EqualTo(new[] { "a", "b" }), "and on the parent it folds the branch shut");
            Assert.That(Selected(tree), Is.EqualTo("a"));
        });
    }

    [Test]
    public void TheKeyboardPlaceIsTheRow_NotTheContainerShowingIt()
    {
        var tree = KeyboardTree(out _);
        Press(tree, Key.DownArrow);   // "a"
        Press(tree, Key.DownArrow);   // "b" - the row the keyboard is on

        // A recycled container: the panel has just bound it to ANOTHER row while it still holds the focus. That is what
        // a scroll does to every container it reuses, and reading the keyboard's place off one made the next arrow step
        // from the wrong row - the focus ring landing a row or two away from the row that was actually selected.
        var recycled = new TreeViewItem { UIContext = TreeLoop.Context };
        tree.PrepareContainer(recycled, tree.Items[0]);   // now shows "a"
        FocusManager.Focus(recycled);

        Press(tree, Key.UpArrow);
        Assert.That(Selected(tree), Is.EqualTo("a"), "up steps from 'b' - the ROW the keyboard is on, not that container's");
    }

    [Test]
    public void ARecycledContainerGivesTheRingBack_AndTakesItAgainWhenTheRowReturns()
    {
        var tree = KeyboardTree(out _);
        Press(tree, Key.DownArrow);   // "a" owns the keyboard place

        var container = new TreeViewItem { UIContext = TreeLoop.Context };
        Bind(tree, container, 0);   // showing "a"
        FocusManager.Focus(container);

        // The scroll carries "a" off-screen and recycles this container onto another row. Keeping the focus here would
        // re-draw the ring on every row the scroll reuses it for.
        Bind(tree, container, 1);   // now showing "b"
        Assert.Multiple(() =>
        {
            Assert.That(container.IsFocused, Is.False, "the ring does not stay on a container showing someone else's row");
            Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(tree), "the tree holds the keyboard while that row has no visual");
        });

        // ...and the row coming back into view takes its focus back, on whichever container now shows it.
        var returned = new TreeViewItem { UIContext = TreeLoop.Context };
        Bind(tree, returned, 0);
        Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(returned), "the row is visible again, so the ring returns to it");
    }

    [Test]
    public void HomeAndEndGoToTheEndsOfTheList()
    {
        var tree = KeyboardTree(out _);
        Press(tree, Key.DownArrow);

        Press(tree, Key.End);
        Assert.That(Selected(tree), Is.EqualTo("b"));

        Press(tree, Key.Home);
        Assert.That(Selected(tree), Is.EqualTo("a"));
    }

    // THE SELECTION GOES BOTH WAYS. A view-model that acts on a choice has to be able to take it back - a list whose
    // selection only it can change stays on the node that was picked, and picking that same node again is no change at
    // all, so the second pick does nothing. (Which is exactly what "add this kind of node" did: one worked, the next
    // one of the same kind did not.)
    [Test]
    public void WritingTheSelectionSelectsAndClearing_LetsTheSameNodeBePickedAgain()
    {
        var tree = KeyboardTree(out var roots);
        var picked = new System.Collections.Generic.List<string>();

        tree.PropertyChanged += (_, e) =>
        {
            if (e.Property == TreeView.SelectedItemProperty && e.NewValue is Node node) picked.Add(node.Name);
        };

        Press(tree, Key.DownArrow);
        Assert.That(Selected(tree), Is.EqualTo("a"));

        tree.SelectedItem = null;
        Assert.That(Selected(tree), Is.Null, "the tree still has a selection it was told to let go of");

        // ...and the same node again IS a change now, so whoever acts on it hears about it a second time.
        tree.SelectedItem = roots[0];
        Assert.That(tree.SelectedItem, Is.SameAs(roots[0]), "writing a node did not select it");

        Assert.That(picked, Is.EqualTo(new[] { "a", "a" }), "the same node picked twice was heard once");
    }

    // A menu is about what is chosen, so a row right-clicked outside the choice becomes the choice - or the menu would
    // act on rows the pointer was never on. A row inside a choice of several keeps it, so the menu acts on them all.
    [Test]
    public void ARowAskedForItsMenu_IsChosen_UnlessItIsAmongTheChosenAlready()
    {
        var tree = KeyboardTree(out _);
        tree.SelectionMode = TreeViewSelectionMode.Extended;
        tree.SelectedItems = new ObservableCollection<object>();
        var a = new TreeViewItem();
        var b = new TreeViewItem();
        Bind(tree, a, 0);
        Bind(tree, b, 1);

        tree.ChooseForMenu(b);
        Assert.That(Selected(tree), Is.EqualTo("b"), "a row outside the choice becomes it");

        tree.OnItemClicked(a, InputModifiers.LeftControl);
        tree.ChooseForMenu(b);
        Assert.That(tree.SelectedItems.Cast<Node>().Select(node => node.Name), Is.EquivalentTo(new[] { "a", "b" }),
            "a row among the chosen keeps the choice");

        tree.ChooseForMenu(a);
        Assert.That(tree.SelectedItems.Count, Is.EqualTo(2));
    }

    [Test]
    public void AKeyTheTreeDoesNotWantIsLeftAlone()
    {
        var tree = KeyboardTree(out _);
        var args = new KeyEventArgs(TreeLoop.Context.Keyboard, Key.Tab, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent
        };

        tree.RaiseEvent(args);

        Assert.That(args.Handled, Is.False, "Tab belongs to navigation - the tree must not swallow it");
    }
}
