using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Resources.Triggers;
using NUnit.Framework;

namespace Adamantium.XamlTests;

// A style whose selector tests the element's properties puts its bases' triggers in force only while the test holds, as
// it does its own. Its bases' setters apply as the bases' own, whatever its selector says.
[TestFixture]
public class StyleBasedOnSelectorConditionTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer());
        UIAppContext.Initialize(_app, null);
    }

    [SetUp]
    public void FreshResources()
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
    }

    [Test]
    public void TheTestNotHolding_TheBasesTriggerDoesNotFire()
    {
        var control = new ToggleSwitch { IsChecked = false, IsEnabled = false };

        CheckedStyle().Attach(control);

        Assert.That(control.Opacity, Is.EqualTo(1));
    }

    [Test]
    public void TheTestComingToHold_TheBasesTriggerFires_AndStopsWithIt()
    {
        var control = new ToggleSwitch { IsChecked = false, IsEnabled = false };
        CheckedStyle().Attach(control);

        control.IsChecked = true;
        Assert.That(control.Opacity, Is.EqualTo(0.5));
        control.IsChecked = false;

        Assert.That(control.Opacity, Is.EqualTo(1));
    }

    [Test]
    public void TheBasesSetter_AppliesWhateverTheTestSays()
    {
        var control = new ToggleSwitch { IsChecked = false };

        CheckedStyle().Attach(control);

        Assert.That(control.Tag, Is.EqualTo("BASE"));
    }

    [Test]
    public void Detached_TheBasesTriggerIsTakenBack()
    {
        var control = new ToggleSwitch { IsChecked = true, IsEnabled = false };
        var style = CheckedStyle();
        style.Attach(control);
        Assume.That(control.Opacity, Is.EqualTo(0.5));

        style.Detach(control);

        Assert.That(control.Opacity, Is.EqualTo(1));
    }

    // ToggleSwitch[IsChecked=True] based on a ToggleButton style that sets Tag and, disabled, makes it half seen.
    private static Style CheckedStyle()
    {
        var theme = new Theme("checked");
        var set = new StyleSet();

        var baseStyle = new Style { Selector = new StyleSelector { Types = { typeof(ToggleButton) } } };
        baseStyle.Setters.Add(new Setter("Tag", "BASE"));
        var disabled = new PropertyTrigger { Property = "IsEnabled", Value = "False" };
        disabled.Add(new Setter("Opacity", "0.5"));
        baseStyle.Triggers.Add(disabled);

        var selector = new StyleSelector { Types = { typeof(ToggleSwitch) } };
        selector.Conditions.Add(new Condition { Property = "IsChecked", Value = "True" });
        var derived = new Style { Selector = selector, BasedOn = new StyleSelector { Types = { typeof(ToggleButton) } } };

        set.Add(baseStyle);
        set.Add(derived);
        theme.AddStyleSet(set);
        return derived;
    }
}
