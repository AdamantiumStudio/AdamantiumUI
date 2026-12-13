using Adamantium.UI.Core.Automation;
using NUnit.Framework;

namespace Adamantium.UI.Audio.Tests;

/// <summary>The meter as mixers have it: up at once, down slowly, the peak held a moment.</summary>
[TestFixture]
public class LevelMeterTests
{
    [Test]
    public void ItRises_AtOnce()
    {
        var meter = new LevelMeter { Value = -12 };

        Assert.That(meter.ShownLevel, Is.EqualTo(-12));
        Assert.That(meter.PeakLevel, Is.EqualTo(-12));
    }

    // 24 dB a second: half a second after -12 went to silence, the bar is at -24, the peak still held.
    [Test]
    public void ItFalls_Slowly_ThePeakHeld()
    {
        var meter = new LevelMeter { Value = -12 };
        meter.Value = -60;

        Assert.That(meter.Advance(0.5), Is.True);
        Assert.That(meter.ShownLevel, Is.EqualTo(-24).Within(1e-9));
        Assert.That(meter.PeakLevel, Is.EqualTo(-12));
    }

    // Past the hold the peak falls too, and once both stand on the level the meter stops drawing.
    [Test]
    public void ItStops_OnceAllHasFallen()
    {
        var meter = new LevelMeter { Value = -12 };
        meter.Value = -60;

        var frames = 0;
        while (meter.Advance(1.0 / 60) && frames < 60 * 30)
        {
            frames++;
        }

        Assert.That(frames, Is.LessThan(60 * 30));
        Assert.That(meter.ShownLevel, Is.EqualTo(-60));
        Assert.That(meter.PeakLevel, Is.EqualTo(-60));
    }

    // Silence comes as negative infinity: it is the bottom of the scale.
    [Test]
    public void Silence_IsTheBottom()
    {
        var meter = new LevelMeter { Value = double.NegativeInfinity };

        Assert.That(meter.Value, Is.EqualTo(meter.Minimum));
        Assert.That(meter.ShownLevel, Is.EqualTo(-60));
    }

    [Test]
    public void ALouderLevelWhileFalling_TakesTheBarUpAgain()
    {
        var meter = new LevelMeter { Value = -6 };
        meter.Value = -60;
        meter.Advance(0.5);
        meter.Value = -10;

        Assert.That(meter.ShownLevel, Is.EqualTo(-10));
        Assert.That(meter.PeakLevel, Is.EqualTo(-6));
    }

    [Test]
    public void ANewScale_StartsFromTheLevel()
    {
        var meter = new LevelMeter { Value = -12 };
        meter.Value = -60;
        meter.Minimum = -90;

        Assert.That(meter.ShownLevel, Is.EqualTo(-60));
        Assert.That(meter.PeakLevel, Is.EqualTo(-60));
    }

    [Test]
    public void ItIsReadAsAProgressBar()
    {
        var meter = new LevelMeter { Value = -20 };

        var peer = meter.GetAutomationPeer();

        Assert.That(peer.ControlType, Is.EqualTo(AutomationControlType.ProgressBar));
        Assert.That(((IRangeValueProvider)peer).Value, Is.EqualTo(-20));
        Assert.That(((IRangeValueProvider)peer).IsReadOnly, Is.True);
    }
}
