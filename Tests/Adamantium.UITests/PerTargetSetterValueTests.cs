using System.Collections.Generic;
using System.Linq;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Resources.Triggers;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>
/// What <c>x:Shared="False"</c> buys, at the end the user sees it: two elements under ONE style each get their own
/// value. Without it a setter hands out the same reference, so anything that belongs to the element it sits on - a
/// ContextMenu (one PlacementTarget), a Popup, a Transform - could not be stated in a theme at all.
/// </summary>
[TestFixture]
public class PerTargetSetterValueTests
{
    private static (Button first, Button second) TwoButtonsUnder(Setter setter)
    {
        var style = new Style();
        style.Selector.Types.Add(typeof(Button));
        style.Setters.Add(setter);

        var first = new Button();
        var second = new Button();
        style.Attach(first);
        style.Attach(second);

        return (first, second);
    }

    // The control arm: this is the behavior x:Shared="False" exists to change, and it has to keep working - sharing is
    // right for a brush and stays the default.
    [Test]
    public void APlainSetterValueIsSharedBetweenTargets()
    {
        var shared = new ContextMenu();

        var (first, second) = TwoButtonsUnder(new Setter("ContextMenu", shared));

        Assert.That(first.ContextMenu, Is.SameAs(shared));
        Assert.That(second.ContextMenu, Is.SameAs(shared));
    }

    [Test]
    public void APerTargetSetterValueGivesEachTargetItsOwn()
    {
        var setter = new Setter("ContextMenu", new PerTargetValue(() => new ContextMenu()));

        var (first, second) = TwoButtonsUnder(setter);

        Assert.That(first.ContextMenu, Is.Not.Null, "the factory has to be called, not stored as the value");
        Assert.That(second.ContextMenu, Is.Not.Null);
        Assert.That(first.ContextMenu, Is.Not.SameAs(second.ContextMenu),
            "a menu belongs to the element it sits on - sharing one is the bug this fixes");
    }

    // A style over its base gives the property twice, and one style may outrank another: the menu no one shows was held
    // by the theme's brushes, and held the element it was made for.
    [Test]
    public void EveryMenuMadeForAnElement_GoesWithIt()
    {
        var made = new List<ContextMenu>();
        var element = new Button();
        StyleMaking(made).Attach(element);
        StyleMaking(made).Attach(element);
        Assume.That(made, Has.Count.EqualTo(2));

        DiscardedVisuals.Publish(element);
        while (TreeLoop.Discards.Drain(64) > 0) { }

        Assert.That(made.Select(menu => menu.IsDiscarded), Is.All.True);
    }

    [Test]
    public void AMenuMadeForAnElement_GoesWithItsStyle()
    {
        var made = new List<ContextMenu>();
        var element = new Button();
        var style = StyleMaking(made);
        style.Attach(element);
        style.Detach(element);

        Assert.That(element.ContextMenu, Is.Null);
        Assert.That(made.Single().IsDiscarded, Is.True);
    }

    [Test]
    public void AMenuATriggerMadeForAnElement_GoesAsTheTriggerLeaves()
    {
        var made = new List<ContextMenu>();
        var trigger = new PropertyTrigger { Property = "IsEnabled", Value = false };
        trigger.Add(SetterMaking(made));
        var style = new Style();
        style.Selector.Types.Add(typeof(Button));
        style.Triggers.Add(trigger);
        var element = new Button();
        style.Attach(element);

        element.IsEnabled = false;
        Assert.That(made.Single().MadeFor, Is.SameAs(element));

        element.IsEnabled = true;
        Assert.That(made.Single().IsDiscarded, Is.True);
    }

    private static Style StyleMaking(List<ContextMenu> made)
    {
        var style = new Style();
        style.Selector.Types.Add(typeof(Button));
        style.Setters.Add(SetterMaking(made));
        return style;
    }

    private static Setter SetterMaking(List<ContextMenu> made) => new("ContextMenu", new PerTargetValue(() =>
    {
        var menu = new ContextMenu();
        made.Add(menu);
        return menu;
    }));

    [Test]
    public void APerTargetTriggerValueGivesEachTargetItsOwn()
    {
        var trigger = new PropertyTrigger { Property = "IsEnabled", Value = false };
        trigger.Add(new Setter("ContextMenu", new PerTargetValue(() => new ContextMenu())));
        var style = new Style();
        style.Selector.Types.Add(typeof(Button));
        style.Triggers.Add(trigger);

        var first = new Button();
        var second = new Button();
        style.Attach(first);
        style.Attach(second);
        first.IsEnabled = false;
        second.IsEnabled = false;

        Assert.That(first.ContextMenu, Is.Not.Null, "the factory has to be called, not written as the value");
        Assert.That(first.ContextMenu, Is.Not.SameAs(second.ContextMenu));
    }
}
