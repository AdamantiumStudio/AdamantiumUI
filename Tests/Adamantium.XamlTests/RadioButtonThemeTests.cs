using System.Collections.Generic;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A chosen radio button is read on the ground it stands on, and is the only chosen one of its group.</summary>
[TestFixture]
public class RadioButtonThemeTests
{
    private FakeApp _app;
    private ThemeManager _themes;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [TestCase("Fluent", "Toggle")]
    [TestCase("Fluent", "PagerPage")]
    [TestCase("MacOs", "Toggle")]
    [TestCase("MacOs", "PagerPage")]
    public void AChosenOneInAToggleLook_HasTheTextColorOfACheckedToggleButton(string theme, string look)
    {
        Use(ThemeNamed(theme));
        var radio = new RadioButton { Content = "Week", IsChecked = true };
        radio.Classes.Add(look);

        var toggle = LabelColorOf(new ToggleButton { Content = "Week", IsChecked = true });
        Assert.Multiple(() =>
        {
            Assert.That(LabelColorOf(radio), Is.EqualTo(toggle));
            Assert.That(toggle, Is.Not.EqualTo(ColorOf("TextFillColorPrimary")), "the accent has a text color of its own");
        });
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void AChosenOneWithARing_HasTheTextColorOfTheWindow(string theme)
    {
        Use(ThemeNamed(theme));

        Assert.That(LabelColorOf(new RadioButton { Content = "Week", IsChecked = true }),
            Is.EqualTo(ColorOf("TextFillColorPrimary")));
    }

    [Test]
    public void TheRowsOfAList_ShareTheGroupNamedInTheirTemplate()
    {
        Use(ThemeNamed("Fluent"));
        var radios = new List<RadioButton>();
        var list = new ItemsControl
        {
            ItemsSource = new[] { "Small", "Medium", "Large" },
            ItemTemplate = new DataTemplate(() =>
            {
                var radio = new RadioButton { GroupName = "size-in-a-list" };
                radios.Add(radio);
                return new TemplateResult { RootComponent = radio };
            })
        };
        Build(list);
        Assert.That(radios, Has.Count.EqualTo(3), "a radio button in every row");

        radios[0].IsChecked = true;
        radios[2].IsChecked = true;

        Assert.That(radios.ConvertAll(radio => radio.IsChecked == true), Is.EqualTo(new[] { false, false, true }));
    }

    [Test]
    public void TwoControlsOfOneTemplate_HaveAGroupEach()
    {
        Use(ThemeNamed("Fluent"));
        var radios = new List<RadioButton>();
        var template = new ControlTemplate(() =>
        {
            var radio = new RadioButton { GroupName = "side-in-a-control" };
            radios.Add(radio);
            return new TemplateResult { RootComponent = radio };
        });
        Build(new ContentControl { Template = template });
        Build(new ContentControl { Template = template });
        Assert.That(radios, Has.Count.EqualTo(2), "a radio button in each control");

        radios[0].IsChecked = true;
        radios[1].IsChecked = true;

        Assert.That(radios.ConvertAll(radio => radio.IsChecked == true), Is.EqualTo(new[] { true, true }));
    }

    private static Color LabelColorOf(ToggleButton button)
    {
        Build(button);
        var label = (ContentPresenter)button.GetTemplateChild("PART_ContentPresenter");
        return ((SolidColorBrush)label.Foreground).Color;
    }

    private Color ColorOf(string key) => _app.ResourceManager.FindResource(key) switch
    {
        SolidColorBrush brush => brush.Color,
        Color color => color,
        var other => throw new AssertionException($"{key} is {other ?? "not found"}")
    };

    private static void Build(Control control)
    {
        TreeLoop.Of(control);
        control.ApplyCurrentTheme();
        TreeLoop.Of(control);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(control);
        control.Measure(new Size<double>(400, 400));
        control.Arrange(new Rect(0, 0, 400, 400));
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(control);
    }

    private void Use(Theme theme)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        _themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = _themes;

        _themes.AddTheme(theme.Name, theme);
        _themes.SetTheme(theme);
        _themes.SetVariant(ThemeVariant.Light);
    }

    private static Theme ThemeNamed(string name) => name switch
    {
        "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
        "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
        _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
    };
}
