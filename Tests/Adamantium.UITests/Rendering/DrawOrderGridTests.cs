using Adamantium.UI.Core;
using Adamantium.UI.Rendering.Retained;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

[TestFixture]
public class DrawOrderGridTests
{
    [Test]
    public void AShapeDrawnLater_OverTheSpot_IsFound()
    {
        var grid = new DrawOrderGrid();
        grid.Note(5, new Rect(10, 10, 20, 20));

        Assert.Multiple(() =>
        {
            Assert.That(grid.HasLaterOver(3, new Rect(25, 25, 10, 10)), Is.True);
            Assert.That(grid.HasLaterOver(5, new Rect(25, 25, 10, 10)), Is.False, "the same place is the same run");
            Assert.That(grid.HasLaterOver(7, new Rect(25, 25, 10, 10)), Is.False, "drawn before it, so under it");
        });
    }

    [Test]
    public void ShapesInOneCell_ThatDoNotTouch_AreNoAnswer()
    {
        var grid = new DrawOrderGrid();
        grid.Note(5, new Rect(0, 0, 5, 5));

        Assert.That(grid.HasLaterOver(3, new Rect(7, 0, 5, 5)), Is.False);
    }

    [Test]
    public void ShapesThatOnlyMeetAtAnEdge_DoNotOverlap()
    {
        var grid = new DrawOrderGrid();
        grid.Note(5, new Rect(0, 0, 16, 16));

        Assert.That(grid.HasLaterOver(3, new Rect(16, 0, 16, 16)), Is.False);
    }

    [Test]
    public void ALargeShape_IsFoundBothWays()
    {
        var grid = new DrawOrderGrid();
        grid.Note(5, new Rect(0, 0, 2000, 1000));
        grid.Note(6, new Rect(3000, 0, 10, 10));

        Assert.Multiple(() =>
        {
            Assert.That(grid.HasLaterOver(3, new Rect(500, 500, 10, 10)), Is.True, "a small one under a large one");
            Assert.That(grid.HasLaterOver(3, new Rect(2500, 0, 1000, 1000)), Is.True, "a large one under a small one");
            Assert.That(grid.HasLaterOver(3, new Rect(2100, 0, 500, 500)), Is.False, "a large one over nothing");
        });
    }

    [Test]
    public void ManyShapesInOneCell_AreAllAsked()
    {
        var grid = new DrawOrderGrid();
        grid.Note(9, new Rect(1, 1, 2, 2));
        for (var i = 0; i < 10; i++) grid.Note(2, new Rect(1, 1, 2, 2));

        Assert.That(grid.HasLaterOver(4, new Rect(0, 0, 4, 4)), Is.True);
    }

    [Test]
    public void ADrawnGroup_LeavesNothingPending()
    {
        var grid = new DrawOrderGrid();
        grid.Note(5, new Rect(10, 10, 20, 20));
        grid.Clear();
        grid.Note(1, new Rect(100, 100, 5, 5));

        Assert.That(grid.HasLaterOver(0, new Rect(10, 10, 20, 20)), Is.False);
    }

    [Test]
    public void AShapeWithNoNumberForAnEdge_LiesEverywhere()
    {
        var grid = new DrawOrderGrid();
        grid.Note(5, new Rect(double.NaN, 0, 10, 10));
        grid.Note(6, new Rect(10, 10, 5, 5));

        Assert.Multiple(() =>
        {
            Assert.That(grid.HasLaterOver(3, new Rect(500, 500, 5, 5)), Is.True, "under it, wherever it is");
            Assert.That(grid.HasLaterOver(5, new Rect(double.NaN, 0, 1, 1)), Is.True, "asked about, it meets the rest");
        });
    }

    [Test]
    public void ShapesFarOffTheWindow_AreStillFound()
    {
        var grid = new DrawOrderGrid();
        grid.Note(5, new Rect(-50, -50, 20, 20));

        Assert.That(grid.HasLaterOver(3, new Rect(-45, -45, 5, 5)), Is.True);
    }
}
