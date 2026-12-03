using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Resources.Triggers;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A style whose selector tests the element's properties ("Border[Width=100]") applies its triggers only while
/// the test holds, as it does its setters: a trigger of the full look of a control does not fire in its other looks.
/// </summary>
[TestFixture]
public class StyleSelectorConditionTriggerTests
{
    // Border[Width=100] with a trigger: Height=50 makes it half seen.
    private static Style WidthStyle(TriggerBase trigger)
    {
        var style = new Style();
        style.Selector.Types.Add(typeof(Border));
        style.Selector.Conditions.Add(new Condition { Property = nameof(Border.Width), Value = "100" });
        style.Triggers.Add(trigger);
        return style;
    }

    private static PropertyTrigger HalfSeenAtHeight50()
    {
        var trigger = new PropertyTrigger { Property = nameof(Border.Height), Value = "50" };
        trigger.Add(new Setter(nameof(Border.Opacity), "0.5"));
        return trigger;
    }

    [Test]
    public void TheSelectorsTestNotHolding_ItsTriggerDoesNotFire()
    {
        var border = new Border { Width = 200, Height = 50 };

        WidthStyle(HalfSeenAtHeight50()).Attach(border);

        Assert.That(border.Opacity, Is.EqualTo(1));
    }

    [Test]
    public void TheSelectorsTestComingToHold_ItsTriggerFires_AndStopsWithIt()
    {
        var border = new Border { Width = 200, Height = 50 };
        WidthStyle(HalfSeenAtHeight50()).Attach(border);

        border.Width = 100;
        Assert.That(border.Opacity, Is.EqualTo(0.5));
        border.Width = 200;

        Assert.That(border.Opacity, Is.EqualTo(1));
    }

    [Test]
    public void TheSelectorsTestHolding_ItsTriggerFollowsItsOwnCondition()
    {
        var border = new Border { Width = 100, Height = 20 };
        WidthStyle(HalfSeenAtHeight50()).Attach(border);
        Assert.That(border.Opacity, Is.EqualTo(1));

        border.Height = 50;
        Assert.That(border.Opacity, Is.EqualTo(0.5));
        border.Height = 20;

        Assert.That(border.Opacity, Is.EqualTo(1));
    }

    // The trigger watches the very property the selector tests: the change that ends the test reaches both.
    [Test]
    public void ATriggerOnTheSelectorsOwnProperty_StopsWithTheTest()
    {
        var trigger = new PropertyTrigger { Property = nameof(Border.Width), Value = "100" };
        trigger.Add(new Setter(nameof(Border.Opacity), "0.5"));
        var border = new Border { Width = 100 };
        WidthStyle(trigger).Attach(border);
        Assert.That(border.Opacity, Is.EqualTo(0.5));

        border.Width = 200;
        Assert.That(border.Opacity, Is.EqualTo(1));
        border.Width = 100;

        Assert.That(border.Opacity, Is.EqualTo(0.5));
    }

    [Test]
    public void TwoTriggersOfTheStyle_BothFollowTheTest()
    {
        var style = WidthStyle(HalfSeenAtHeight50());
        var second = new PropertyTrigger { Property = nameof(Border.Height), Value = "50" };
        second.Add(new Setter(nameof(Border.Tag), "seen"));
        style.Triggers.Add(second);
        var border = new Border { Width = 100, Height = 50 };
        style.Attach(border);
        Assert.That(border.Tag, Is.EqualTo("seen"));

        border.Width = 200;

        Assert.Multiple(() =>
        {
            Assert.That(border.Opacity, Is.EqualTo(1));
            Assert.That(border.Tag, Is.Null);
        });
    }

    [Test]
    public void AMultiTriggerOfTheStyle_FollowsTheSelectorsTestToo()
    {
        var trigger = new MultiTrigger();
        trigger.Conditions.Add(new Condition { Property = nameof(Border.Height), Value = "50" });
        trigger.Add(new Setter(nameof(Border.Opacity), "0.5"));
        var border = new Border { Width = 200, Height = 50 };

        WidthStyle(trigger).Attach(border);
        Assert.That(border.Opacity, Is.EqualTo(1));
        border.Width = 100;

        Assert.That(border.Opacity, Is.EqualTo(0.5));
    }

    [Test]
    public void Detached_ItsTriggerIsTakenBack_AndHearsNoMore()
    {
        var border = new Border { Width = 100, Height = 50 };
        var style = WidthStyle(HalfSeenAtHeight50());
        style.Attach(border);
        Assert.That(border.Opacity, Is.EqualTo(0.5));

        style.Detach(border);
        border.Width = 200;
        border.Width = 100;

        Assert.That(border.Opacity, Is.EqualTo(1));
    }
}
