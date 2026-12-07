using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A step of a path may be an index: <c>Hours[0]</c>, <c>Crew[1].Mass</c>, <c>Limits[max]</c>. It is read and
/// written like a member, follows the collection's changes, and a cell, a tree's children or a column's type read the same
/// paths a binding does.</summary>
[TestFixture]
public class IndexedPathBindingTests
{
    private static Border Bound(IndexedShip ship,string path, BindingMode mode = BindingMode.OneWay)
    {
        var target = new Border();
        target.SetBinding("Width", new Binding(path) { Source = ship, Mode = mode });
        BindingUpdateQueue.Flush();
        return target;
    }

    [TestCase("Hours[0]", new[] { "Hours", "[0]" })]
    [TestCase("Parts[1].Mass", new[] { "Parts", "[1]", "Mass" })]
    [TestCase("[2]", new[] { "[2]" })]
    [TestCase("Grid[3][4].Cell", new[] { "Grid", "[3]", "[4]", "Cell" })]
    [TestCase("Limits[max]", new[] { "Limits", "[max]" })]
    [TestCase("Plain.Name", new[] { "Plain", "Name" })]
    public void APath_SplitsIntoItsSteps(string path, string[] steps)
    {
        Assert.That(PathSegments.Split(path), Is.EqualTo(steps));
    }

    [TestCase("Hours[1]", 2)]
    [TestCase("Readings[2]", 30)]
    [TestCase("Plain[0]", 5)]
    [TestCase("Parts[1].Mass", 200)]
    [TestCase("Limits[max]", 90)]
    [TestCase("Points[1].X", 3)]
    [TestCase("ByDeck[10]", 4)]
    [TestCase("ByDeck[-5]", 7)]
    [TestCase("Fixed[top]", 50)]
    [TestCase("Table[1,0]", 3)]
    [TestCase("Cells[1, 2]", 6)]
    [TestCase("Keyed[7]", 70)]
    [TestCase("Keyed[seven]", 5)]
    [TestCase("Hidden[2]", 9)]
    [TestCase("ByDay[Friday]", 5)]
    [TestCase("ById[6f9619ff-8b86-d011-b42d-00cf4fc964ff]", 11)]
    [TestCase("ByTime[01:30:00]", 15)]
    [TestCase("Settings[Theme]", 8)]
    [TestCase("Settings[0]", 8)]
    [TestCase("FromOne[2,2]", 22)]
    [TestCase("Rows[1][0]", 3)]
    [TestCase("Fleet[200].Mass", 200)]
    public void AnIndex_IsRead(string path, double expected)
    {
        Assert.That(Bound(new IndexedShip(), path).Width, Is.EqualTo(expected));
    }

    [Test]
    public void AReplacedItem_IsFollowed()
    {
        var ship = new IndexedShip();
        var target = Bound(ship, "Readings[1]");

        ship.Readings[1] = 25;
        BindingUpdateQueue.Flush();

        Assert.That(target.Width, Is.EqualTo(25), "the collection said it changed and the binding did not look again");
    }

    [Test]
    public void AReplacedItemOnTheWay_MovesTheBindingToTheNewOne()
    {
        var ship = new IndexedShip();
        var old = ship.Parts[0];
        var target = Bound(ship, "Parts[0].Mass");

        ship.Parts[0] = new IndexedPart { Mass = 150 };
        BindingUpdateQueue.Flush();
        old.Mass = 999;
        BindingUpdateQueue.Flush();

        Assert.That(target.Width, Is.EqualTo(150), "the binding stayed on the part that was replaced");
    }

    [Test]
    public void AReplacedRow_InAPathOfIndexes_MovesTheBindingToTheNewRow()
    {
        var ship = new IndexedShip();
        var old = ship.Rows[0];
        var target = Bound(ship, "Rows[0][1]");

        ship.Rows[0] = [5, 6];
        BindingUpdateQueue.Flush();
        old[1] = 99;
        BindingUpdateQueue.Flush();

        Assert.That(target.Width, Is.EqualTo(6), "the binding stayed on the row that was replaced");
    }

    [Test]
    public void AnItemsChange_ThatMovesTheIndex_IsFollowed()
    {
        var ship = new IndexedShip();
        var target = Bound(ship, "Readings[0]");

        ship.Readings.Insert(0, 5);
        BindingUpdateQueue.Flush();

        Assert.That(target.Width, Is.EqualTo(5));
    }

    [TestCase("Hours[2]")]
    [TestCase("Readings[0]")]
    [TestCase("Plain[1]")]
    [TestCase("Limits[min]")]
    [TestCase("Parts[0].Mass")]
    [TestCase("Table[0,1]")]
    [TestCase("Cells[0,0]")]
    public void ATwoWayWrite_LandsInTheItem(string path)
    {
        var ship = new IndexedShip();
        var target = Bound(ship, path, BindingMode.TwoWay);

        target.Width = 77;
        BindingUpdateQueue.Flush();

        Assert.That(TreeChildResolver.ForValuePath(path)(ship), Is.EqualTo(77.0), "the write went nowhere");
    }

    [Test]
    public void ATwoWayWrite_IntoAStructInAList_IsPutBack()
    {
        var ship = new IndexedShip();
        var target = Bound(ship, "Points[0].Y", BindingMode.TwoWay);

        target.Width = 40;
        BindingUpdateQueue.Flush();

        Assert.That(ship.Points[0].Y, Is.EqualTo(40), "the write landed in a copy of the point");
    }

    // Past the end, or a key not there: nothing to show yet, as with a member not set - not a crash out of the binding.
    [TestCase("Hours[7]")]
    [TestCase("Readings[3]")]
    [TestCase("Plain[-1]")]
    [TestCase("Limits[mid]")]
    [TestCase("ByDeck[3]")]
    [TestCase("Fixed[bottom]")]
    [TestCase("Table[2,0]")]
    [TestCase("Cells[5,5]")]
    [TestCase("Hidden[3]")]
    [TestCase("FromOne[0,0]")]
    [TestCase("ByDay[Monday]")]
    public void AnIndexWithNothingThere_ReadsAsNothing(string path)
    {
        var target = Bound(new IndexedShip(), path);

        Assert.That(target.Width, Is.NaN);
    }

    [TestCase("Code[1]", 'b')]
    [TestCase("Code[5]", null)]
    public void AStringIndex_ReadsACharacterOrNothing(string path, char? expected)
    {
        Assert.That(TreeChildResolver.ForValuePath(path)(new IndexedShip()), Is.EqualTo(expected));
    }

    [TestCase("Hours[first]", "'[first]'")]
    [TestCase("Hours[1", "'[1'")]
    [TestCase("Table[1]", "'[1]'")]
    [TestCase("Parts[0].", "''")]
    [TestCase("Parts..Mass[0]", "''")]
    [TestCase("Parts[0]Mass", "''")]
    [TestCase("Names[Smith, John]", "'[Smith, John]'")]
    [TestCase("ByDay[Someday]", "'[Someday]'")]
    [TestCase("ByDay[Monday, Tuesday]", "'[Monday, Tuesday]'")]
    public void AnIndexTheTypeCannotTake_IsReported(string path, string broken)
    {
        // The binding's own failure, not the shared trace: another test's flush may take the trace's suspects first.
        var expression = BindingEngine.GetBindingExpression(Bound(new IndexedShip(), path), MeasurableUIComponent.WidthProperty);

        Assert.Multiple(() =>
        {
            Assert.That(expression.Status, Is.EqualTo(BindingStatus.PathError));
            Assert.That(expression.Failure, Does.Contain(broken), "nothing said where the path broke");
        });
    }

    [TestCase("HasKids", "HasKids")]
    [TestCase("Flags[HasKids]", null)]
    [TestCase("Flags[0][1]", null)]
    [TestCase("Info.HasKids", null)]
    [TestCase("[0]", null)]
    [TestCase("", null)]
    public void ARecordsMember_IsWhatAPathReadsOffIt(string path, string member)
    {
        Assert.That(PathSegments.RecordMember(path), Is.EqualTo(member));
    }

    [Test]
    public void AnIndexerHiddenByADerivedType_IsNotReached()
    {
        Assert.That(TreeChildResolver.ForValuePath("[0]")(new IndexedDerived()), Is.EqualTo(2));
    }

    // The source subscribed to speaks, whatever sender its event names.
    [Test]
    public void ASourceRaisingWithNoSender_IsFollowed()
    {
        var source = new SenderlessSource { Value = 1 };
        var target = new Border();
        target.SetBinding("Width", new Binding("Value") { Source = source });
        BindingUpdateQueue.Flush();

        source.Value = 2;
        BindingUpdateQueue.Flush();

        Assert.That(target.Width, Is.EqualTo(2));
    }

    // Its setter is the interface's, and a read-only type answers it by throwing: such an index is only read.
    [Test]
    public void AnIndexerOnlyAnInterfaceHas_IsReadOnly()
    {
        var accessor = PathSegments.Find(typeof(ExplicitReadings), "[0]");

        Assert.Multiple(() =>
        {
            Assert.That(accessor.CanRead, Is.True);
            Assert.That(accessor.CanWrite, Is.False);
        });
    }

    [Test]
    public void AColumnPath_WithAnIndex_KnowsItsType()
    {
        var setter = TreeChildResolver.SetterForPath("Hours[1]");
        var ship = new IndexedShip();

        Assert.Multiple(() =>
        {
            Assert.That(setter(ship, "12"), Is.True, "a cell edit typed as text could not be written");
            Assert.That(ship.Hours[1], Is.EqualTo(12));
        });
    }
}
