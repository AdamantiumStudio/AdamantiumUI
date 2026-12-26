using Adamantium.UI.Core;
using Adamantium.UI.Platforms.IOS;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>Where a window torn off lies over the one that fills an iPad: 1000 wide and 700 high, below a status bar of
/// 24.</summary>
public class FloatingWindowPlaceTests
{
    private static readonly Rect Room = new(0, 24, 1000, 700);

    [Test]
    public void AWindowWithRoomForIt_LiesWhereItIsWanted()
    {
        var wanted = new Rect(200, 100, 480, 360);

        Assert.That(FloatingWindowPlace.Fit(wanted, Room), Is.EqualTo(wanted));
    }

    [Test]
    public void AWindowLargerThanTheRoom_IsMadeAsLarge() =>
        Assert.That(FloatingWindowPlace.Fit(new Rect(0, 24, 1400, 900), Room), Is.EqualTo(Room));

    [TestCase(-900, 100)]
    [TestCase(2000, 100)]
    [TestCase(100, -500)]
    [TestCase(100, 2000)]
    public void AWindowCarriedOut_CanStillBeTakenByItsCaption(double left, double top)
    {
        var place = FloatingWindowPlace.Fit(new Rect(left, top, 480, 360), Room);

        Assert.That(place.Y, Is.InRange(Room.Y, Room.Bottom - 20), "its caption is out of sight");
        Assert.That(place.Right, Is.GreaterThan(Room.X + 40));
        Assert.That(place.X, Is.LessThan(Room.Right - 40));
    }

    [Test]
    public void AWindowSmallerThanWhatIsToBeSeenOfIt_StaysWhole()
    {
        var place = FloatingWindowPlace.Fit(new Rect(2000, 2000, 40, 20), Room);

        Assert.That(place, Is.EqualTo(new Rect(960, 704, 40, 20)));
    }
}
