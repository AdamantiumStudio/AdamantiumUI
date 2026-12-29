using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A progress bar has a least length along the way it runs, and is a thin bar across it.</summary>
[TestFixture]
public class ProgressBarThemeTests
{
    private const double Room = 400;

    private FakeApp _app;
    private ThemeManager _themes;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void AVerticalBar_IsNarrow_AndHasALeastHeight(string theme)
    {
        var desired = DesiredSizeOf(theme, Orientation.Vertical);

        Assert.Multiple(() =>
        {
            Assert.That(desired.Width, Is.GreaterThan(0).And.LessThan(12), "as wide as its track");
            Assert.That(desired.Height, Is.GreaterThan(90), "long enough to be read");
        });
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void AHorizontalBar_IsLow_AndHasALeastWidth(string theme)
    {
        var desired = DesiredSizeOf(theme, Orientation.Horizontal);

        Assert.Multiple(() =>
        {
            Assert.That(desired.Height, Is.GreaterThan(0).And.LessThan(12), "as high as its track");
            Assert.That(desired.Width, Is.GreaterThan(90), "long enough to be read");
        });
    }

    private Size<double> DesiredSizeOf(string theme, Orientation orientation)
    {
        Use(ThemeNamed(theme));
        var bar = new ProgressBar { Orientation = orientation, Value = 50 };
        TreeLoop.Of(bar);
        bar.ApplyCurrentTheme();
        TreeLoop.Of(bar);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(bar);
        bar.Measure(new Size<double>(Room, Room));
        return bar.DesiredSize;
    }

    private void Use(Theme theme)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        _themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = _themes;

        _themes.AddTheme(theme.Name, theme);
        _themes.SetTheme(theme);
    }

    private static Theme ThemeNamed(string name) => name switch
    {
        "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
        "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
        _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
    };
}
