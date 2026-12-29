using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using NUnit.Framework;

namespace Adamantium.UITests;

// The chrome layer is where a canvas's panels are PLACED. A pane says which edge it wants and whether it reserves the
// room it takes; everything else - what happens when two want the same edge, what a docked one costs the canvas, where
// one dropped in the middle ends up - is arithmetic here, and these are about that arithmetic.
public class CanvasChromeTests
{
    private const double Room = 400;

    private static CanvasPane Pane(CanvasPanePlacement placement, double width = 80, double height = 40,
        bool docked = false)
    {
        return new CanvasPane
        {
            Placement = placement,
            Width = width,
            Height = height,
            IsDocked = docked
        };
    }

    // The panes are the layer's CHILDREN, exactly as a canvas's template leaves them - the layer takes them up on the
    // first sync and places them from there.
    private static CanvasChromeLayer Laid(params CanvasPane[] panes)
    {
        var layer = new CanvasChromeLayer { PaneInset = new Thickness(10), PaneGap = 8 };

        foreach (var pane in panes) layer.Children.Add(pane);

        layer.Sync();
        layer.Measure(new Size<double>(Room, Room), force: true);
        layer.Arrange(new Rect(0, 0, Room, Room));

        return layer;
    }

    [Test]
    public void APaneSitsAgainstTheEdgeItAsksFor()
    {
        var pane = Pane(CanvasPanePlacement.TopLeft);
        Laid(pane);

        Assert.That(pane.Bounds.X, Is.EqualTo(10));
        Assert.That(pane.Bounds.Y, Is.EqualTo(10));
    }

    // Measured from the FAR edge, not from the near one: a right-hand panel whose left edge was placed would drift off
    // the canvas the moment it got wider than the arithmetic expected.
    [Test]
    public void ARightHandPaneIsMeasuredFromTheRightEdge()
    {
        var pane = Pane(CanvasPanePlacement.TopRight, width: 120);
        Laid(pane);

        Assert.That(pane.Bounds.X, Is.EqualTo(Room - 10 - 120));
    }

    [Test]
    public void ABottomCenterPaneIsCenteredAcrossTheViewport()
    {
        var pane = Pane(CanvasPanePlacement.BottomCenter, width: 100, height: 30);
        Laid(pane);

        Assert.That(pane.Bounds.X, Is.EqualTo((Room - 100) / 2));
        Assert.That(pane.Bounds.Y, Is.EqualTo(Room - 10 - 30));
    }

    // Two panels asking for one corner is not a mistake and must not look like one: they stack, in the order they were
    // given, with the gap between them.
    [Test]
    public void TwoPanesInOneSlotStackInsteadOfCoveringEachOther()
    {
        var first = Pane(CanvasPanePlacement.TopLeft, height: 40);
        var second = Pane(CanvasPanePlacement.TopLeft, height: 25);
        Laid(first, second);

        Assert.That(first.Bounds.Y, Is.EqualTo(10));
        Assert.That(second.Bounds.Y, Is.EqualTo(10 + 40 + 8));
    }

    // A pane stacked upwards from the bottom, so the one written first is the one nearest the edge - which is what
    // reading the markup top to bottom leads anyone to expect.
    [Test]
    public void PanesAtTheBottomStackUpwards()
    {
        var first = Pane(CanvasPanePlacement.BottomLeft, height: 40);
        var second = Pane(CanvasPanePlacement.BottomLeft, height: 25);
        Laid(first, second);

        Assert.That(first.Bounds.Y, Is.EqualTo(Room - 10 - 40));
        Assert.That(second.Bounds.Y, Is.EqualTo(Room - 10 - 40 - 8 - 25));
    }

    // A tall rail up the left side and the map in the bottom-left corner of a short canvas: the rail is given only the
    // height above the map, and scrolls what does not fit, rather than running over the map.
    [Test]
    public void ATopPaneIsGivenOnlyTheHeightAboveTheBottomCorner()
    {
        var rail = new CanvasPane { Placement = CanvasPanePlacement.TopLeft, Content = new Border { Width = 50, Height = 300 } };
        var map = Pane(CanvasPanePlacement.BottomLeft, width: 120, height: 100);
        var inspector = new CanvasPane { Placement = CanvasPanePlacement.TopRight, Content = new Border { Width = 90, Height = 340 } };
        var corner = Pane(CanvasPanePlacement.BottomRight, width: 60, height: 40);
        Laid(rail, map, inspector, corner);

        Assert.Multiple(() =>
        {
            Assert.That(rail.Bounds.Bottom, Is.LessThanOrEqualTo(map.Bounds.Y - 8));
            Assert.That(map.Bounds.X, Is.EqualTo(10), "the map keeps its corner");
            Assert.That(inspector.Bounds.Bottom, Is.LessThanOrEqualTo(corner.Bounds.Y - 8));
        });
    }

    [Test]
    public void ATopPaneWithRoomToSpare_KeepsItsOwnHeight()
    {
        var rail = new CanvasPane { Placement = CanvasPanePlacement.TopLeft, Content = new Border { Width = 50, Height = 200 } };
        var map = Pane(CanvasPanePlacement.BottomLeft, width: 120, height: 100);
        Laid(rail, map);

        Assert.That(rail.Bounds.Height, Is.EqualTo(200));
    }

    // The map carried off its corner and back: the rail's room is measured again each way, or it stays cut short with
    // the map gone, or runs over it once it is back.
    [Test]
    public void APaneLeavingItsCorner_MeasuresTheTopStackAgain()
    {
        var rail = new CanvasPane { Placement = CanvasPanePlacement.TopLeft, Content = new Border { Width = 50, Height = 300 } };
        var map = Pane(CanvasPanePlacement.BottomLeft, width: 120, height: 100);
        var layer = Laid(rail, map);

        map.Placement = CanvasPanePlacement.Free;
        Assert.That(layer.IsMeasureValid, Is.False, "a pane changing corner changes what the others are given");

        layer.Measure(new Size<double>(Room, Room));
        layer.Arrange(new Rect(0, 0, Room, Room));
        Assert.That(rail.Bounds.Height, Is.EqualTo(300), "the whole height once the map is away");

        map.Placement = CanvasPanePlacement.BottomLeft;
        layer.Measure(new Size<double>(Room, Room));
        layer.Arrange(new Rect(0, 0, Room, Room));
        Assert.That(rail.Bounds.Bottom, Is.LessThanOrEqualTo(map.Bounds.Y - 8), "and above it again once it is back");
    }

    // A canvas too short for the map and the rail both: the rail keeps its grip's height, to be taken hold of.
    [Test]
    public void ATopPaneIsNeverShorterThanItsFloor()
    {
        var rail = new CanvasPane
        {
            Placement = CanvasPanePlacement.TopLeft, MinHeight = 24, Content = new Border { Width = 50, Height = 300 }
        };
        var map = Pane(CanvasPanePlacement.BottomLeft, width: 120, height: 390);
        Laid(rail, map);

        Assert.That(rail.Bounds.Height, Is.EqualTo(24));
    }

    private static void Relaid(CanvasChromeLayer layer)
    {
        layer.Measure(new Size<double>(Room, Room), force: true);
        layer.Arrange(new Rect(0, 0, Room, Room));
    }

    // Folded in its corner, a pane keeps the room it had open: its grip stays where it stood, and a press there opens it
    // again.
    [Test]
    public void AFoldedRightHandPane_KeepsItsGripWhereItStood()
    {
        var pane = Pane(CanvasPanePlacement.TopRight, width: 120);
        var layer = Laid(pane);

        pane.IsOpen = false;
        Relaid(layer);

        Assert.That(pane.Bounds.X, Is.EqualTo(Room - 10 - 120).Within(0.5));
    }

    // ...but CARRIED folded to an edge, it stands against that edge, where the hand put it - not a whole open width
    // away from it, in the middle of the page.
    [Test]
    public void AFoldedPaneCarriedToTheRightEdge_StandsAgainstIt()
    {
        var pane = Pane(CanvasPanePlacement.TopRight, width: 120);
        pane.SnapsToEdges = true;
        var layer = Laid(pane);
        pane.IsOpen = false;
        Relaid(layer);

        pane.MoveBy(new Vector2<double>(-200, 150));
        Relaid(layer);
        pane.MoveBy(new Vector2<double>(Room, 0));
        Relaid(layer);

        Assert.Multiple(() =>
        {
            Assert.That(pane.Placement, Is.EqualTo(CanvasPanePlacement.Right), "it did not stick to the edge");
            Assert.That(pane.Bounds.X + pane.Bounds.Width, Is.EqualTo(Room - 10).Within(0.5), "not against the edge");
        });

        pane.IsOpen = true;
        Relaid(layer);

        Assert.That(pane.Bounds.X, Is.EqualTo(Room - 10 - 120).Within(0.5), "opened, it takes its room again");
    }

    // A corner is where a pane stands in it - lifted over the view bar, or so tall that its middle is near the edge's
    // own: carried straight along the bottom, it goes from corner to corner.
    [TestCase(200, 40, TestName = "Lifted over the view bar")]
    [TestCase(300, 0, TestName = "Taller than two thirds of the canvas")]
    public void APaneCarriedAcrossFromACorner_StandsInTheOther(double height, double bar)
    {
        var pane = Pane(CanvasPanePlacement.BottomRight, width: 160, height: height);
        pane.SnapsToEdges = true;
        var layer = Laid(bar > 0 ? [pane, Pane(CanvasPanePlacement.BottomCenter, width: 200, height: bar)] : [pane]);

        pane.MoveBy(new Vector2<double>(-Room, 0));
        Relaid(layer);
        Assert.That(pane.Placement, Is.EqualTo(CanvasPanePlacement.BottomLeft));

        pane.MoveBy(new Vector2<double>(Room, 0));
        Relaid(layer);
        Assert.That(pane.Placement, Is.EqualTo(CanvasPanePlacement.BottomRight));
    }

    [Test]
    public void AFreePaneSitsWhereItWasPut()
    {
        var pane = Pane(CanvasPanePlacement.Free, width: 80, height: 40);

        pane.Anchor = CanvasPane.AnchorFor(new Vector2<double>(123, 77), new Size<double>(Room, Room), new Size<double>(80, 40));
        Laid(pane);

        Assert.That(pane.Bounds.X, Is.EqualTo(123).Within(0.5));
        Assert.That(pane.Bounds.Y, Is.EqualTo(77).Within(0.5));
    }

    // ...AND STAYS WHERE IT WAS PUT WHEN THE WINDOW CHANGES SIZE. Held in pixels, a panel parked against the right
    // edge is left standing in the middle of a wider window, and every panel has to be dragged back.
    [Test]
    public void AFreePaneKeepsItsPlaceWhenTheRoomChangesSize()
    {
        var pane = Pane(CanvasPanePlacement.Free, width: 80, height: 40);
        var layer = Laid(pane);

        // Three quarters of the way across and a quarter of the way down.
        pane.Anchor = new Vector2<double>(0.75, 0.25);
        layer.Measure(new Size<double>(Room, Room), force: true);
        layer.Arrange(new Rect(0, 0, Room, Room));

        Assert.That(pane.Bounds.X, Is.EqualTo(0.75 * (Room - 80)).Within(0.5));

        var wider = Room * 2;

        layer.Measure(new Size<double>(wider, wider), force: true);
        layer.Arrange(new Rect(0, 0, wider, wider));

        Assert.Multiple(() =>
        {
            Assert.That(pane.Bounds.X, Is.EqualTo(0.75 * (wider - 80)).Within(0.5), "it did not travel with the window");
            Assert.That(pane.Bounds.Y, Is.EqualTo(0.25 * (wider - 40)).Within(0.5), "it did not travel with the window");
        });
    }

    // A pane that cannot be reached is a pane that is gone, and an edgeless plane has no corner to find it in.
    [Test]
    public void APaneIsNeverPlacedOffTheEdge()
    {
        var pane = Pane(CanvasPanePlacement.Free, width: 80, height: 40);
        pane.Anchor = new Vector2<double>(5, 5);
        Laid(pane);

        Assert.That(pane.Bounds.X, Is.EqualTo(Room - 80));
        Assert.That(pane.Bounds.Y, Is.EqualTo(Room - 40));
    }

    [Test]
    public void AFloatingPaneTakesNoRoomFromTheCanvas()
    {
        var layer = Laid(Pane(CanvasPanePlacement.Left, width: 60));

        Assert.That(layer.Inset(), Is.EqualTo(new Thickness(0)));
    }

    [Test]
    public void ADockedPaneTakesItsWidthAndItsInsetFromTheSideItIsOn()
    {
        var layer = Laid(Pane(CanvasPanePlacement.Left, width: 60, docked: true));

        Assert.That(layer.Inset(), Is.EqualTo(new Thickness(70, 0, 0, 0)), "the pane and the strip it stands off by");
    }

    [Test]
    public void ADockedBarAtTheBottomTakesHeightAndNotWidth()
    {
        var layer = Laid(Pane(CanvasPanePlacement.BottomCenter, width: 100, height: 30, docked: true));

        Assert.That(layer.Inset(), Is.EqualTo(new Thickness(0, 0, 0, 40)));
    }

    // Two docked to one edge sit one above the other, so together they take the width of the WIDER - not of both, which
    // is what summing them would claim and what would leave a strip of the plane nobody could reach.
    [Test]
    public void TwoPanesDockedToOneEdgeTakeTheWiderAndNotTheSum()
    {
        var layer = Laid(
            Pane(CanvasPanePlacement.TopLeft, width: 60, docked: true),
            Pane(CanvasPanePlacement.BottomLeft, width: 90, docked: true));

        Assert.That(layer.Inset(), Is.EqualTo(new Thickness(100, 0, 0, 0)));
    }

    // A pane that FOLLOWS the selection is shown by there being one. With no canvas behind the layer there is no
    // selection either, so it stays out of the way rather than parking itself in a corner.
    [Test]
    public void APaneThatFollowsTheSelectionIsHiddenWhileNothingIsSelected()
    {
        var pane = Pane(CanvasPanePlacement.Selection);
        Laid(pane);

        Assert.That(pane.Visibility, Is.EqualTo(Visibility.Collapsed));
    }

    // EACH EDGE PULLS ITS OWN WAY, and that is the whole rule: the right one widens the pane when it is pulled right,
    // the left one when it is pulled left. One edge doing both - wider one way, narrower the other - is a direction
    // that has to be learned, and learned again for every side the pane is docked to.
    [Test]
    public void TheRightEdgeWidensWhenItIsPulledRight()
    {
        var pane = Pane(CanvasPanePlacement.Free, width: 200);
        pane.MinResizeWidth = 100;

        Assert.That(pane.Widened(200, 60, Room, Dock.Right), Is.EqualTo(260));
        Assert.That(pane.Widened(200, -60, Room, Dock.Right), Is.EqualTo(140));
    }

    [Test]
    public void TheLeftEdgeWidensWhenItIsPulledLeft()
    {
        var pane = Pane(CanvasPanePlacement.Free, width: 200);
        pane.MinResizeWidth = 100;

        Assert.That(pane.Widened(200, -60, Room, Dock.Left), Is.EqualTo(260));
        Assert.That(pane.Widened(200, 60, Room, Dock.Left), Is.EqualTo(140));
    }

    // ...AND THE OTHER EDGE STAYS PUT. A free pane is placed by its anchor, and an anchor is a fraction of the room it
    // can travel across - which shrinks as the pane widens. So a width written on its own slides the pane sideways:
    // pulled by its RIGHT edge it grew leftwards, away from the hand.
    [Test]
    [TestCase(Dock.Right)]
    [TestCase(Dock.Left)]
    public void WideningAFreePaneLeavesTheOtherEdgeWhereItWas(Dock pulled)
    {
        var pane = Pane(CanvasPanePlacement.Free, width: 120, height: 60);
        var layer = Laid(pane);

        pane.Anchor = new Vector2<double>(0.5, 0.5);
        layer.Measure(new Size<double>(Room, Room), force: true);
        layer.Arrange(new Rect(0, 0, Room, Room));

        var left = pane.Bounds.X;
        var right = pane.Bounds.X + pane.Bounds.Width;

        // THE PANE'S OWN ARITHMETIC, the same two calls a press and a move make. The drag itself cannot be staged - it
        // reads the pointer off the device - but what it does to the pane is this and nothing else.
        pane.HoldingEdge(pulled, left, right);
        pane.SizeTo(180, new Size<double>(Room, Room));

        layer.Measure(new Size<double>(Room, Room), force: true);
        layer.Arrange(new Rect(0, 0, Room, Room));

        if (pulled == Dock.Right)
        {
            Assert.That(pane.Bounds.X, Is.EqualTo(left).Within(0.5), "pulled by the right edge, it moved leftwards");
            Assert.That(pane.Bounds.X + pane.Bounds.Width, Is.EqualTo(right + 60).Within(0.5),
                "pulled by the right edge, that edge did not follow the hand");
        }
        else
        {
            Assert.That(pane.Bounds.X + pane.Bounds.Width, Is.EqualTo(right).Within(0.5),
                "pulled by the left edge, the right one moved");
            Assert.That(pane.Bounds.X, Is.EqualTo(left - 60).Within(0.5),
                "pulled by the left edge, that edge did not follow the hand");
        }
    }

    // A panel pulled to nothing is a panel with no edge left to pull back out by.
    [Test]
    public void ItCannotBePulledNarrowerThanItsFloor()
    {
        var pane = Pane(CanvasPanePlacement.TopRight, width: 200);
        pane.MinResizeWidth = 160;

        Assert.That(pane.Widened(200, -400, Room, Dock.Right), Is.EqualTo(160));
    }

    // ...nor wider than the canvas, which would leave nothing behind it to look at.
    [Test]
    public void ItCannotBePulledWiderThanTheViewport()
    {
        var pane = Pane(CanvasPanePlacement.TopRight, width: 200);

        Assert.That(pane.Widened(200, 5000, Room, Dock.Right), Is.EqualTo(Room));
    }

    // A viewport narrower than the floor: the floor wins, because Clamp throws when the ceiling is below it - and a
    // window dragged very narrow is not a reason for the canvas to fall over.
    [Test]
    public void AViewportNarrowerThanTheFloorDoesNotBreakTheArithmetic()
    {
        var pane = Pane(CanvasPanePlacement.TopRight, width: 200);
        pane.MinResizeWidth = 160;

        Assert.That(pane.Widened(200, 5000, room: 40), Is.EqualTo(160));
    }
}
