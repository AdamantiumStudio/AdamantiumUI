using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Adorners;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The focus ring stands clear of a label that ends its control.</summary>
[TestFixture]
public class FocusRingThemeTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void ALabeledControl_HasItsRingFartherOff_ThanOneWithAnEdge(string theme)
    {
        Use(theme);
        var button = OutsetRound(new Button { Content = "Go" });
        var toggled = new RadioButton { Content = "Week" };
        toggled.Classes.Add("Toggle");

        Assert.Multiple(() =>
        {
            Assert.That(OutsetRound(new CheckBox { Content = "Crew" }), Is.GreaterThan(button));
            Assert.That(OutsetRound(new RadioButton { Content = "Crew" }), Is.GreaterThan(button));
            Assert.That(OutsetRound(new ToggleSwitch { Content = "Crew" }), Is.GreaterThan(button));
            Assert.That(OutsetRound(toggled), Is.EqualTo(button), "it wears the toggle button's edge");
        });
    }

    private static double OutsetRound(ButtonBase control)
    {
        var window = new Window { Width = 300, Height = 200, Content = control };
        for (var i = 0; i < 3; i++)
        {
            TreeLoop.Of(window);
            window.ApplyCurrentTheme();
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        }

        window.AdornerLayer.SetFocus(control);
        var ring = window.AdornerLayer.Adorners.OfType<FocusAdorner>().Single();
        ring.ApplyCurrentTheme();
        Assert.That(ring.Template, Is.Not.Null, "the theme still draws it");
        return ring.Outset;
    }

    private void Use(string name)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        Theme theme = name switch
        {
            "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
            "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
            _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
        };
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }
}
