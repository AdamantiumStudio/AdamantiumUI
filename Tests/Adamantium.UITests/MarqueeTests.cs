using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>Running text: a child wider than the marquee moved across it - held, moved, held, back - and one that fits
/// left standing.</summary>
[TestFixture]
public class MarqueeTests
{
    // A child of 300 in a marquee of 100, at 30 DIPs a second, held 1.5 s: 200 to move in 6.67 s.
    [Test]
    public void AChildTooWide_IsMovedAcross_HeldAtBothEnds()
    {
        var marquee = Laid(childWidth: 300, width: 100);

        Assert.That(marquee.DesiredSize.Width, Is.EqualTo(100));
        Assert.That(marquee.Overflow, Is.EqualTo(200));

        marquee.Advance(1.0);
        Assert.That(marquee.Offset, Is.Zero, "held at its beginning");

        marquee.Advance(1.0);
        Assert.That(marquee.Offset, Is.EqualTo(15).Within(1e-9));
        Relayout(marquee);
        Assert.That(marquee.Child.Bounds.X, Is.EqualTo(-15).Within(1e-9));

        // 8.5 s in: moved from 1.5 s to 8.17 s, held until 9.67 s.
        marquee.Advance(6.5);
        Assert.That(marquee.Offset, Is.EqualTo(200), "held at its end");

        // 10 s in: the run of 9.67 s began again.
        marquee.Advance(1.5);
        Assert.That(marquee.Offset, Is.Zero, "back at its beginning");
    }

    [Test]
    public void AChildThatFits_StandsStill()
    {
        var marquee = Laid(childWidth: 60, width: 100);

        marquee.Advance(10);

        Assert.That(marquee.Overflow, Is.Zero);
        Assert.That(marquee.Offset, Is.Zero);
        Assert.That(marquee.DesiredSize.Width, Is.EqualTo(60));
    }

    // Wider again, it was moved; made to fit, it is back at its beginning.
    [Test]
    public void MadeToFit_ItIsBackAtItsBeginning()
    {
        var marquee = Laid(childWidth: 300, width: 100);
        marquee.Advance(3);
        Assert.That(marquee.Offset, Is.GreaterThan(0));

        ((Border)marquee.Child).Width = 80;
        Relayout(marquee);

        Assert.That(marquee.Offset, Is.Zero);
        Assert.That(marquee.Child.Bounds.X, Is.Zero);
    }

    // The next song, still too wide: it begins at its beginning, held, not where the one before had got to.
    [Test]
    public void AChildOfAnotherWidth_BeginsItsRunAnew()
    {
        var marquee = Laid(childWidth: 300, width: 100);
        marquee.Advance(5);
        Assert.That(marquee.Offset, Is.GreaterThan(0));

        ((Border)marquee.Child).Width = 280;
        Relayout(marquee);
        marquee.Advance(1.0);

        Assert.That(marquee.Offset, Is.Zero);
    }

    // Faster, it goes on from where the child is, not from where the time would put it at the new speed.
    [Test]
    public void AnotherSpeed_GoesOnFromWhereItIs()
    {
        var marquee = Laid(childWidth: 300, width: 100);
        marquee.Advance(2.0);
        Assert.That(marquee.Offset, Is.EqualTo(15).Within(1e-9));

        marquee.Speed = 60;
        marquee.Advance(0);
        Assert.That(marquee.Offset, Is.EqualTo(15).Within(1e-9));
        marquee.Advance(0.5);
        Assert.That(marquee.Offset, Is.EqualTo(45).Within(1e-9));
    }

    // Stopped and moving again, it is held at its beginning first.
    [Test]
    public void StoppedAndMovingAgain_ItIsHeldAtItsBeginningFirst()
    {
        var marquee = Laid(childWidth: 300, width: 100);
        marquee.Advance(5);

        marquee.Speed = 0;
        marquee.Speed = 30;
        marquee.Advance(1.0);

        Assert.That(marquee.Offset, Is.Zero);
    }

    // No speed that is a number: held; a number again, it moves.
    [TestCase(double.PositiveInfinity)]
    [TestCase(double.NaN)]
    public void ASpeedThatIsNoNumber_HoldsIt_AndSpoilsNothing(double speed)
    {
        var marquee = Laid(childWidth: 300, width: 100);
        marquee.Pause = System.TimeSpan.Zero;

        marquee.Speed = speed;
        marquee.Advance(1);
        Assert.That(marquee.Offset, Is.Zero);

        marquee.Speed = 30;
        marquee.Advance(1);
        Assert.That(marquee.Offset, Is.EqualTo(30).Within(1e-9));
    }

    [Test]
    public void NoSpeed_HoldsItAtItsBeginning()
    {
        var marquee = Laid(childWidth: 300, width: 100);
        marquee.Speed = 0;

        marquee.Advance(5);

        Assert.That(marquee.Offset, Is.Zero);
    }

    [Test]
    public void WhatDoesNotShow_IsCutOff()
    {
        Assert.That(new Marquee().ClipToBounds, Is.True);
    }

    private static Marquee Laid(double childWidth, double width)
    {
        var marquee = new Marquee { Child = new Border { Width = childWidth, Height = 20 } };
        marquee.Measure(new Size<double>(width, 40));
        marquee.Arrange(new Rect(0, 0, System.Math.Min(width, marquee.DesiredSize.Width), 20));
        return marquee;
    }

    private static void Relayout(Marquee marquee)
    {
        marquee.Measure(new Size<double>(100, 40), force: true);
        marquee.Arrange(new Rect(0, 0, marquee.DesiredSize.Width, 20));
    }
}
