using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A color button given no size has a swatch to see and press, in each theme; one given a small size has it.</summary>
[TestFixture]
public class ColorPickerButtonSizeThemeTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    private ColorPickerButton Laid(string name, ColorPickerButton button)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        Theme theme = name switch
        {
            "Fluent" => new Fluent(),
            "Graphite" => new Graphite(),
            _ => new MacOs()
        };
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);

        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.VerticalAlignment = VerticalAlignment.Top;
        TreeLoop.Of(button);
        button.ApplyCurrentTheme();
        TreeLoop.Of(button);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(button);
        TreeLoop.Flush(button);
        button.Measure(new Size<double>(300, 200));
        button.Arrange(new Rect(0, 0, 300, 200));
        return button;
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void WithNoSizeGiven_TheSwatchHasOne(string theme)
    {
        var swatch = (Border)Laid(theme, new ColorPickerButton()).GetTemplateChild("PART_Swatch");

        Assert.Multiple(() =>
        {
            Assert.That(swatch.RenderSize.Width, Is.GreaterThanOrEqualTo(32));
            Assert.That(swatch.RenderSize.Height, Is.GreaterThanOrEqualTo(12));
        });
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void ASmallSizeGiven_IsHeld(string theme)
    {
        var button = Laid(theme, new ColorPickerButton { Width = 24, Height = 18 });
        var swatch = (Border)button.GetTemplateChild("PART_Swatch");

        Assert.Multiple(() =>
        {
            Assert.That(button.RenderSize, Is.EqualTo(new Size<double>(24, 18)));
            Assert.That(swatch.RenderSize.Width, Is.LessThan(24));
            Assert.That(swatch.RenderSize.Height, Is.LessThan(18));
        });
    }
}
