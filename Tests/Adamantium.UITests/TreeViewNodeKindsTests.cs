using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Adamantium.Core.Collections;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A tree of nodes of several kinds, each kind's template naming its own children, and branches a style opens.</summary>
[TestFixture]
public class TreeViewNodeKindsTests
{
    private TestLoop _loop;

    [SetUp]
    public void BeOnALoop() => _loop = new TestLoop();

    [TearDown]
    public void LeaveTheLoop() => _loop.Dispose();

    [Test]
    public void EachKindGivesTheChildrenItsOwnTemplateNames()
    {
        var fleet = new Fleet(new Ship(new Sailor(), new Sailor()));
        var tree = new TreeView { ItemTemplateSelector = Kinds(), ItemsSource = new List<object> { fleet } };

        var before = Nodes(tree);
        Open(tree, 0);
        Open(tree, 1);

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo(new object[] { fleet }));
            Assert.That(Nodes(tree), Is.EqualTo((object[])[fleet, fleet.Ships[0], .. fleet.Ships[0].Crew]));
            Assert.That(Rows(tree).Last().HasChildren, Is.False, "a kind whose template names no children is a leaf");
        });
    }

    [Test]
    public void ASelectorGivenAfterTheItems_IsReadToo()
    {
        var tree = new TreeView { ItemsSource = new List<object> { new Fleet(new Ship()) } };
        tree.ItemTemplateSelector = Kinds();

        Assert.That(Rows(tree)[0].HasChildren, Is.True);
    }

    [Test]
    public void ANodeGivingAnotherCollection_ByItsKindsOwnMember_IsReadAgain()
    {
        var fleet = new Fleet(new Ship());
        var tree = new TreeView { ItemTemplateSelector = Kinds(), ItemsSource = new List<object> { fleet } };
        Open(tree, 0);

        fleet.Ships = [new Ship(), new Ship()];

        Assert.That(Nodes(tree), Is.EqualTo((object[])[fleet, .. fleet.Ships]));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void AStyleSayingExpanded_OpensEveryBranch(bool isStyleFirst)
    {
        var style = new Style();
        style.Setters.Add(new Setter(nameof(TreeViewItem.IsExpanded), "True"));
        var fleet = new Fleet(new Ship(new Sailor()));
        var tree = new TreeView { ItemTemplateSelector = Kinds() };
        if (isStyleFirst)
        {
            tree.ItemContainerStyle = style;
            tree.ItemsSource = new List<object> { fleet };
        }
        else
        {
            tree.ItemsSource = new List<object> { fleet };
            tree.ItemContainerStyle = style;
        }

        Assert.That(Nodes(tree), Is.EqualTo(new object[] { fleet, fleet.Ships[0], fleet.Ships[0].Crew[0] }));
    }

    private static void Open(TreeView tree, int index) => tree.SetRowExpanded(Rows(tree)[index], true);

    private static List<TreeRow> Rows(TreeView tree) => tree.Items.Cast<TreeRow>().ToList();

    private static object[] Nodes(TreeView tree) => Rows(tree).Select(row => row.Node).ToArray();

    private static DataTemplateSet Kinds()
    {
        var kinds = new DataTemplateSet();
        kinds.Templates.Add(new HierarchicalDataTemplate(Header)
            { DataType = typeof(Fleet), ItemsSource = new Binding(nameof(Fleet.Ships)) });
        kinds.Templates.Add(new HierarchicalDataTemplate(Header)
            { DataType = typeof(Ship), ItemsSource = new Binding(nameof(Ship.Crew)) });
        kinds.Templates.Add(new DataTemplate(Header) { DataType = typeof(Sailor) });
        return kinds;
    }

    private static TemplateResult Header() => new() { RootComponent = new Border() };

    private sealed class Fleet(params Ship[] ships) : INotifyPropertyChanged
    {
        private TrackingCollection<Ship> _ships = [.. ships];

        public event PropertyChangedEventHandler PropertyChanged;

        public TrackingCollection<Ship> Ships
        {
            get => _ships;
            set
            {
                _ships = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Ships)));
            }
        }
    }

    private sealed class Ship(params Sailor[] crew)
    {
        public TrackingCollection<Sailor> Crew { get; } = [.. crew];
    }

    private sealed class Sailor;
}
