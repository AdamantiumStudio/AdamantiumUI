using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Templates;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>Running text: content wider than the marquee moved across it - round and round as a ribbon, or to its end
/// and back - and content that fits left standing.</summary>
[TestFixture]
public class MarqueeTests
{
    // Content of 300 in a marquee of 100, at 30 DIPs a second, a gap of 40, held 1.5 s: moved round in 340 / 30 = 11.33 s.
    [Test]
    public void AsARibbon_ItsBeginningComesAgainRightAfterItsEnd()
    {
        var marquee = Laid(contentWidth: 300, width: 100);

        Assert.That(marquee.IsRibbon, Is.True);
        Assert.That(marquee.DesiredSize.Width, Is.EqualTo(100));

        marquee.Advance(1.0);
        Assert.That(marquee.Offset, Is.Zero, "held with its beginning in place");

        // 9.5 s in: 240 moved - past the end of the content, the copy coming in after the gap.
        marquee.Advance(8.5);
        Assert.That(marquee.Offset, Is.EqualTo(240).Within(1e-9));
        Relayout(marquee);
        var copy = marquee.Copy;
        Assert.That(copy.Visibility, Is.EqualTo(Visibility.Visible));
        Assert.That(copy.Bounds.X, Is.EqualTo(-240 + 340).Within(1e-9), "the copy after the content and the gap");

        // 13 s in: round once in 1.5 + 11.33 s, held again with the beginning in place.
        marquee.Advance(3.5);
        Assert.That(marquee.Offset, Is.EqualTo(0).Within(1e-9));
    }

    // Down the marquee, as credits: content of 300 high in 100, moved up, the copy under it after the gap.
    [Test]
    public void Vertically_ItRunsUp_TheCopyUnderIt()
    {
        var marquee = new Marquee
        {
            Orientation = UI.Controls.Panels.Orientation.Vertical,
            Content = "news",
            ContentTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 80, Height = 300 } }),
        };
        marquee.Measure(new Size<double>(120, 100));
        marquee.Arrange(new Rect(0, 0, 120, 100));
        Assert.That(marquee.DesiredSize, Is.EqualTo(new Size<double>(80, 100)));
        Assert.That(marquee.Overflow, Is.EqualTo(200));

        marquee.Advance(5.0);
        marquee.Measure(new Size<double>(120, 100), force: true);
        marquee.Arrange(new Rect(0, 0, 120, 100));

        Assert.That(marquee.Shown.Bounds.Y, Is.EqualTo(-105).Within(1e-9));
        Assert.That(marquee.Shown.Bounds.X, Is.Zero);
        Assert.That(marquee.Copy.Bounds.Y, Is.EqualTo(-105 + 340).Within(1e-9));
    }

    // To its end, held, and back: 200 to move in 6.67 s, held 1.5 s at each end.
    [Test]
    public void ToItsEndAndBack_ItIsHeldAtBothEnds()
    {
        var marquee = Laid(contentWidth: 300, width: 100);
        marquee.Behavior = MarqueeBehavior.Return;

        marquee.Advance(2.0);
        Assert.That(marquee.Offset, Is.EqualTo(15).Within(1e-9));

        // 8.5 s in: moved from 1.5 s to 8.17 s, held until 9.67 s.
        marquee.Advance(6.5);
        Assert.That(marquee.Offset, Is.EqualTo(200), "held at its end");
        Relayout(marquee);
        Assert.That(marquee.Copy.Visibility, Is.EqualTo(Visibility.Collapsed), "no copy");

        // 10 s in: the run of 9.67 s began again.
        marquee.Advance(1.5);
        Assert.That(marquee.Offset, Is.Zero, "back at its beginning");
    }

    // An element stands in one place only: it is not shown twice, and runs to its end and back.
    [Test]
    public void ContentThatIsAnElement_RunsToItsEndAndBack()
    {
        var element = new Border { Width = 300, Height = 20 };
        var marquee = new Marquee { Content = element };
        marquee.Measure(new Size<double>(100, 40));
        marquee.Arrange(new Rect(0, 0, 100, 20));

        marquee.Advance(9.0);
        Relayout(marquee);

        Assert.That(marquee.IsRibbon, Is.False);
        Assert.That(marquee.Offset, Is.EqualTo(200), "held at its end, not run round");
        Assert.That(marquee.Copy.Visibility, Is.EqualTo(Visibility.Collapsed));
        Assert.That(element.Bounds.X, Is.EqualTo(-200));
    }

    // Other content in its place, the element is let go - not discarded: it can be shown again.
    [Test]
    public void AnElementReplaced_IsLetGo_NotDiscarded()
    {
        var element = new Border { Width = 300, Height = 20 };
        var marquee = new Marquee { Content = element };

        marquee.Content = "text";
        marquee.Content = element;
        marquee.Measure(new Size<double>(100, 40));

        Assert.That(element.IsDiscarded, Is.False);
        Assert.That(element.VisualParent, Is.SameAs(marquee));
        Assert.That(marquee.DesiredSize.Width, Is.EqualTo(100));
    }

    // Made wide enough for its content while running: it stands still, at its beginning, and has no copy.
    [Test]
    public void MadeToFit_ItIsBackAtItsBeginning()
    {
        var marquee = Laid(contentWidth: 300, width: 100);
        marquee.Advance(5);
        Assert.That(marquee.Offset, Is.GreaterThan(0));

        marquee.Measure(new Size<double>(400, 40), force: true);
        marquee.Arrange(new Rect(0, 0, 400, 20));

        Assert.That(marquee.Offset, Is.Zero);
        Assert.That(marquee.Copy.Visibility, Is.EqualTo(Visibility.Collapsed));
    }

    // Run past its end, in the gap: what is in sight, and read, is the copy coming in.
    [Test]
    public void PastTheContentsEnd_TheCopyIsRead()
    {
        var marquee = Laid(contentWidth: 300, width: 100);

        marquee.Advance(1.5 + 310 / 30.0);
        Relayout(marquee);

        Assert.That(marquee.Offset, Is.GreaterThan(300));
        Assert.That(marquee.Read, Is.SameAs(marquee.Copy));
    }

    // A narrower gap than it had got into: its beginning again, the copy where it began - not somewhere in the content.
    [Test]
    public void ANarrowerGapItWasIn_BeginsItAgain()
    {
        var marquee = Laid(contentWidth: 300, width: 100);
        marquee.Gap = 200;
        Relayout(marquee);
        marquee.Advance(1.5 + 480 / 30.0);
        Assert.That(marquee.Offset, Is.EqualTo(480).Within(1e-9));

        marquee.Gap = 0;
        Relayout(marquee);
        marquee.Advance(0.5);

        Assert.That(marquee.Offset, Is.Zero, "held with its beginning in place");
    }

    // Run to its end and back, a gap is nothing: changing it keeps the hold at the end as it was.
    [Test]
    public void ToItsEndAndBack_AGapChanged_ChangesNothing()
    {
        var marquee = Laid(contentWidth: 300, width: 100);
        marquee.Behavior = MarqueeBehavior.Return;
        marquee.Advance(9.0);
        Assert.That(marquee.Offset, Is.EqualTo(200));

        marquee.Gap = 90;
        marquee.Advance(0.7);

        Assert.That(marquee.Offset, Is.Zero, "the hold at its end ran out as it would have");
    }

    [Test]
    public void ContentThatFits_StandsStill()
    {
        var marquee = Laid(contentWidth: 60, width: 100);

        marquee.Advance(10);

        Assert.That(marquee.Overflow, Is.Zero);
        Assert.That(marquee.Offset, Is.Zero);
        Assert.That(marquee.DesiredSize.Width, Is.EqualTo(60));
    }

    // The next song, still too wide: it begins at its beginning, held, not where the one before had got to.
    [Test]
    public void ContentOfAnotherWidth_BeginsItsRunAnew()
    {
        var marquee = Laid(contentWidth: 300, width: 100);
        marquee.Advance(5);
        Assert.That(marquee.Offset, Is.GreaterThan(0));

        marquee.ContentTemplate = TemplateOf(280);
        Relayout(marquee);
        marquee.Advance(1.0);

        Assert.That(marquee.Offset, Is.Zero);
    }

    // Faster, it goes on from where the content is, not from where the time would put it at the new speed.
    [Test]
    public void AnotherSpeed_GoesOnFromWhereItIs()
    {
        var marquee = Laid(contentWidth: 300, width: 100);
        marquee.Advance(2.0);
        Assert.That(marquee.Offset, Is.EqualTo(15).Within(1e-9));

        marquee.Speed = 60;
        marquee.Advance(0);
        Assert.That(marquee.Offset, Is.EqualTo(15).Within(1e-9));
        marquee.Advance(0.5);
        Assert.That(marquee.Offset, Is.EqualTo(45).Within(1e-9));
    }

    // Another gap while it runs: it goes on from where it is, the copy nearer or farther behind.
    [Test]
    public void AnotherGap_GoesOnFromWhereItIs()
    {
        var marquee = Laid(contentWidth: 300, width: 100);
        marquee.Advance(5.0);
        Assert.That(marquee.Offset, Is.EqualTo(105).Within(1e-9));

        marquee.Gap = 80;
        Relayout(marquee);
        marquee.Advance(0);
        Assert.That(marquee.Offset, Is.EqualTo(105).Within(1e-9));
        marquee.Advance(1.0);
        Assert.That(marquee.Offset, Is.EqualTo(135).Within(1e-9));
        Relayout(marquee);
        Assert.That(marquee.Copy.Bounds.X, Is.EqualTo(-135 + 380).Within(1e-9));
    }

    // Stopped and moving again, it is held at its beginning first.
    [Test]
    public void StoppedAndMovingAgain_ItIsHeldAtItsBeginningFirst()
    {
        var marquee = Laid(contentWidth: 300, width: 100);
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
        var marquee = Laid(contentWidth: 300, width: 100);
        marquee.Pause = System.TimeSpan.Zero;

        marquee.Speed = speed;
        marquee.Advance(1);
        Assert.That(marquee.Offset, Is.Zero);

        marquee.Speed = 30;
        marquee.Advance(1);
        Assert.That(marquee.Offset, Is.EqualTo(30).Within(1e-9));
    }

    [Test]
    public void WhatDoesNotShow_IsCutOff()
    {
        Assert.That(new Marquee().ClipToBounds, Is.True);
    }

    // Content a template shows at a width of its own: what a song's title of that width would be.
    private static Marquee Laid(double contentWidth, double width)
    {
        var marquee = new Marquee { Content = "song", ContentTemplate = TemplateOf(contentWidth) };
        marquee.Measure(new Size<double>(width, 40));
        marquee.Arrange(new Rect(0, 0, System.Math.Min(width, marquee.DesiredSize.Width), 20));
        return marquee;
    }

    private static DataTemplate TemplateOf(double width) =>
        new(() => new TemplateResult { RootComponent = new Border { Width = width, Height = 20 } });

    private static void Relayout(Marquee marquee)
    {
        marquee.Measure(new Size<double>(100, 40), force: true);
        marquee.Arrange(new Rect(0, 0, marquee.DesiredSize.Width, 20));
    }
}
