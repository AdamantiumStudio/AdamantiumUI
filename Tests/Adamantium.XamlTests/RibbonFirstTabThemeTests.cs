using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>Where the first tab of a ribbon stands in each theme: at the band's edge where nothing is before it, after
/// the application's commands where they are.</summary>
[TestFixture]
public class RibbonFirstTabThemeTests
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
    public void WithNothingBeforeIt_ItStandsAtTheEdge(string theme)
    {
        Use(theme);

        Assert.That(LeftOfFirstTab(new Ribbon()), Is.EqualTo(0).Within(0.01));
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void WithCommandsBeforeIt_ItStandsAfterThem(string theme)
    {
        Use(theme);
        var modules = new RibbonDropDownButton { Content = "Modules" };

        var left = LeftOfFirstTab(new Ribbon { StripContent = modules });

        Assert.That(modules.ActualWidth, Is.GreaterThan(0));
        Assert.That(left, Is.GreaterThan(modules.ActualWidth));
    }

    private void Use(string name)
    {
        Theme theme = name switch
        {
            "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
            "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
            _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
        };

        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static double LeftOfFirstTab(Ribbon ribbon)
    {
        ribbon.Items.Add(new RibbonTab { Header = "Ship" });
        TreeLoop.Of(ribbon);
        ribbon.ApplyCurrentTheme();
        TreeLoop.Of(ribbon);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(ribbon);
        TreeLoop.Flush(ribbon);
        ribbon.Measure(new Size<double>(600, 200));
        ribbon.Arrange(new Rect(0, 0, 600, 200));

        var left = 0.0;
        for (IUIComponent part = ribbon.GetVisualDescendants().OfType<RibbonTabHeader>().First(); part != ribbon;
             part = part.VisualParent)
        {
            left += part.Bounds.X;
        }

        return left;
    }
}
