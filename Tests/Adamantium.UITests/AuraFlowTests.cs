using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A living aura breathes however it was brought to life: a style, a binding or an inspector writes its
/// properties without the setters, and the clock it flows with must run all the same.</summary>
[TestFixture]
public class AuraFlowTests
{
    private static Aura Worn()
    {
        var element = new Border();
        new Rendering.TestRoot(10, 10).Add(element);
        var aura = new Aura { Radius = 8, Color = Colors.Red };
        element.Aura = aura;
        return aura;
    }

    [Test]
    public void TurbulenceWrittenWithoutTheSetter_SetsTheAuraFlowing()
    {
        var clock = TreeLoop.Animations.NoiseClock;
        Assume.That(clock.Advancing, Is.False, "precondition: nothing else holds the clock");
        var aura = Worn();

        aura.SetCurrentValue(Aura.TurbulenceProperty, 1.0);
        var flowing = clock.Advancing;
        // A clock let go stops at its next tick.
        aura.SetCurrentValue(Aura.IsEnabledProperty, false);
        TreeLoop.Animations.Tick(0.1);
        var stopped = !clock.Advancing;
        aura.SetCurrentValue(Aura.IsEnabledProperty, true);
        var again = clock.Advancing;
        aura.SetCurrentValue(Aura.TurbulenceProperty, 0.0);
        TreeLoop.Animations.Tick(0.1);

        Assert.Multiple(() =>
        {
            Assert.That(flowing, Is.True, "brought to life as an inspector does");
            Assert.That(stopped, Is.True, "switched off, it lets the clock go");
            Assert.That(again, Is.True, "switched on again, it flows again");
            Assert.That(clock.Advancing, Is.False, "still again, it lets the clock go");
        });
    }
}
