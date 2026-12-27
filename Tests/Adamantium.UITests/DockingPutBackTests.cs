using System.Linq;
using Adamantium.Mathematics;
using Adamantium.Navigation;
using Adamantium.UI.Controls.Docking;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>What was carried off a layout and let go nowhere stands where it stood: the same tab, side and size.</summary>
[TestFixture]
public class DockingPutBackTests
{
    private static PaneGroupNode Group(params string[] panes)
    {
        var group = new PaneGroupNode();
        foreach (var pane in panes) group.Add(pane);
        return group;
    }

    private static DockingLayout Editor()
    {
        var documents = Group("scene", "game");
        var layout = new DockingLayout();
        layout.Roots.Add(new DockingRoot(documents, isMain: true) { DocumentWell = documents });
        layout.MovePane("game", documents, DockZone.Right);
        layout.DockBeside(layout.Main.Content, DockZone.Left, Group("hierarchy"), PaneLength.Pixels(180));
        layout.DockBeside(layout.Main.Content, DockZone.Right, Group("inspector", "history", "colors"), PaneLength.Pixels(240));
        layout.Split(layout.FindGroup("inspector"), DockZone.Bottom, Group("assets"), 0.3);
        layout.DockBeside(layout.DocumentWell, DockZone.Bottom, Group("console"), PaneLength.Pixels(160));
        layout.Normalize();
        return layout;
    }

    private static DockingRoot CarryPane(DockingLayout layout, string id, out PanePlace place)
    {
        place = layout.PlaceOf(layout.FindGroup(id), id);
        layout.RemovePane(id);
        var carried = Group(id);
        var root = new DockingRoot(carried) { DocumentWell = carried };
        layout.Roots.Add(root);
        return root;
    }

    [TestCase("scene")]
    [TestCase("game")]
    [TestCase("hierarchy")]
    [TestCase("inspector")]
    [TestCase("history")]
    [TestCase("colors")]
    [TestCase("assets")]
    [TestCase("console")]
    public void APaneCarriedOff_IsPutBackWhereItStood(string id)
    {
        var layout = Editor();
        var home = layout.FindGroup(id);
        home.ActiveIndex = home.PaneIds.IndexOf(id);
        var before = DockingLayoutSerializer.Save(layout);

        var root = CarryPane(layout, id, out var place);
        var isBack = layout.PutBack(root, place);

        Assert.Multiple(() =>
        {
            Assert.That(isBack, Is.True);
            Assert.That(DockingLayoutSerializer.Save(layout), Is.EqualTo(before));
        });
    }

    [TestCase("scene")]
    [TestCase("hierarchy")]
    [TestCase("inspector")]
    [TestCase("assets")]
    [TestCase("console")]
    public void APanelCarriedOff_IsPutBackWhereItStood(string id)
    {
        var layout = Editor();
        var before = DockingLayoutSerializer.Save(layout);

        var place = layout.PlaceOf(layout.FindGroup(id));
        var isBack = layout.PutBack(layout.TearOffGroup(layout.FindGroup(id)), place);

        Assert.Multiple(() =>
        {
            Assert.That(isBack, Is.True);
            Assert.That(DockingLayoutSerializer.Save(layout), Is.EqualTo(before));
        });
    }

    [Test]
    public void TheOnlyDocuments_ArePutBackIntoTheirPlace()
    {
        var documents = Group("scene", "game");
        var layout = new DockingLayout();
        layout.Roots.Add(new DockingRoot(documents, isMain: true) { DocumentWell = documents });
        layout.DockBeside(documents, DockZone.Right, Group("inspector"), PaneLength.Pixels(240));
        var before = DockingLayoutSerializer.Save(layout);

        var place = layout.PlaceOf(documents);
        layout.PutBack(layout.TearOffGroup(documents), place);

        Assert.That(DockingLayoutSerializer.Save(layout), Is.EqualTo(before));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void APanelPutAway_IsPutAwayAgain(bool isWhole)
    {
        var layout = Editor();
        var hierarchy = layout.FindGroup("hierarchy");
        layout.CollapseGroup(hierarchy);
        var before = DockingLayoutSerializer.Save(layout);

        var place = layout.PlaceOf(hierarchy);
        var root = isWhole ? layout.TearOffGroup(hierarchy) : CarryPane(layout, "hierarchy", out place);
        layout.PutBack(root, place);

        Assert.That(DockingLayoutSerializer.Save(layout), Is.EqualTo(before));
    }

    [Test]
    public void APlaceGoneMeanwhile_IsSaid()
    {
        var layout = Editor();
        var root = CarryPane(layout, "assets", out var place);
        foreach (var id in new[] { "inspector", "history", "colors" }) layout.RemovePane(id);

        Assert.Multiple(() =>
        {
            Assert.That(layout.PutBack(root, place), Is.False);
            Assert.That(layout.Roots, Does.Contain(root), "still where it was carried");
        });
    }

    [Test]
    public void PanelsWrittenCollapsed_StartPutAwayAtTheirEdge()
    {
        var area = new DockingArea { DividerThickness = 0 };
        area.Children.Add(Panel("documents", DockZone.Center, PaneGroupState.Collapsed));
        area.Children.Add(Panel("inner", DockZone.Left, PaneGroupState.Collapsed));
        area.Children.Add(Panel("outer", DockZone.Left, PaneGroupState.Collapsed));
        area.Children.Add(Panel("inspector", DockZone.Right, PaneGroupState.Docked));
        area.Measure(new Size<double>(1000, 800));

        var bar = area.Layout.Main.Bars[DockZone.Left];

        Assert.Multiple(() =>
        {
            Assert.That(bar.SelectMany(group => group.PaneIds), Is.EquivalentTo(new[] { "inner", "outer" }));
            Assert.That(bar.Select(group => group.RestoreLength), Is.All.EqualTo(PaneLength.Pixels(210)), "comes back as wide");
            Assert.That(area.Layout.FindGroup("documents").State, Is.EqualTo(PaneGroupState.Docked), "no edge to be put away at");
            Assert.That(area.Layout.FindGroup("inspector").State, Is.EqualTo(PaneGroupState.Docked));
        });
    }

    private static PaneGroup Panel(string id, DockZone zone, PaneGroupState state)
    {
        var group = new PaneGroup { Zone = zone, State = state, Size = 210 };
        group.Items.Add(new Pane { Id = id, Header = id, Kind = PaneKind.Tool });
        return group;
    }
}
