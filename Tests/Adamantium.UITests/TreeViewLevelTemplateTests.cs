using Adamantium.Core.Collections;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>EACH LEVEL OF A FLAT TREE IS DRAWN AND STYLED AS ITS TEMPLATE SAYS: a HierarchicalDataTemplate's own
/// ItemTemplate and ItemContainerStyle are what its children's rows take - the same as a nested tree reads them - and a
/// level that names neither takes its parent's.</summary>
[TestFixture]
public class TreeViewLevelTemplateTests
{
    private TestLoop _loop;

    [SetUp]
    public void BeOnALoop() => _loop = new TestLoop();

    [TearDown]
    public void LeaveTheLoop() => _loop.Dispose();

    [Test]
    public void AChildRowTakesTheTemplateAndStyleItsParentLevelNames()
    {
        var leaf = new DataTemplate(() => new TemplateResult { RootComponent = new Border() });
        var leafStyle = new Style();
        var rootStyle = new Style();
        var branch = new HierarchicalDataTemplate(() => new TemplateResult { RootComponent = new Border() })
        {
            ItemsSource = new Binding(nameof(SearchedNode.Children)),
            ItemTemplate = leaf,
            ItemContainerStyle = leafStyle
        };

        var scene = new SearchedNode("scene");
        var light = new SearchedNode("light", scene);
        var tree = new TreeView
        {
            ItemTemplate = branch,
            ItemContainerStyle = rootStyle,
            ItemsSource = new TrackingCollection<SearchedNode> { scene }
        };

        var rootRow = new TreeRow(scene, 0, true);
        var childRow = new TreeRow(light, 1, false);

        var root = (TreeViewItem)tree.GetContainerForItem(rootRow);
        var child = (TreeViewItem)tree.GetContainerForItem(childRow);
        tree.PrepareContainer(root, rootRow);
        tree.PrepareContainer(child, childRow);

        Assert.Multiple(() =>
        {
            Assert.That(root.HeaderTemplate, Is.SameAs(branch), "the root row is not drawn by the tree's template");
            Assert.That(root.Styles, Does.Contain(rootStyle), "the root row is not styled by the tree's style");
            Assert.That(child.HeaderTemplate, Is.SameAs(leaf), "the child row is not drawn by its level's template");
            Assert.That(child.Styles, Does.Contain(leafStyle), "the child row is not styled by its level's style");
            Assert.That(child.Styles, Does.Not.Contain(rootStyle), "the child row wears the root level's style too");
        });

        // RECYCLED across levels, as a scrolled flat tree hands rows out: the root's row bound to the child takes the
        // child level's style off and on, and back.
        tree.PrepareContainer(root, childRow);
        var asChild = (root.HeaderTemplate, root.Styles.Contains(leafStyle), root.Styles.Contains(rootStyle));
        tree.PrepareContainer(root, rootRow);

        Assert.Multiple(() =>
        {
            Assert.That(asChild, Is.EqualTo((leaf, true, false)), "a recycled row still has its old level's look");
            Assert.That(root.HeaderTemplate, Is.SameAs(branch));
            Assert.That(root.Styles, Does.Contain(rootStyle), "a row back on its level lost its style");
            Assert.That(root.Styles, Does.Not.Contain(leafStyle), "a row back on its level has the other's style");
        });
    }

    // A level that names nothing of its own takes its parent's - the template recurses, as it always has.
    [Test]
    public void ALevelNamingNothingTakesItsParents()
    {
        var branch = new HierarchicalDataTemplate(() => new TemplateResult { RootComponent = new Border() })
        {
            ItemsSource = new Binding(nameof(SearchedNode.Children))
        };
        var rootStyle = new Style();

        var scene = new SearchedNode("scene");
        var light = new SearchedNode("light", scene);
        var tree = new TreeView
        {
            ItemTemplate = branch,
            ItemContainerStyle = rootStyle,
            ItemsSource = new TrackingCollection<SearchedNode> { scene }
        };

        var childRow = new TreeRow(light, 1, false);
        var child = (TreeViewItem)tree.GetContainerForItem(childRow);
        tree.PrepareContainer(child, childRow);

        Assert.Multiple(() =>
        {
            Assert.That(child.HeaderTemplate, Is.SameAs(branch));
            Assert.That(child.Styles, Does.Contain(rootStyle));
        });
    }
}
