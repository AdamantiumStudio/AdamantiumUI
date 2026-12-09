using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A drop-down's row that cannot be chosen now reads so in every theme: its text grayed, not as a row that
/// can.</summary>
[TestFixture]
public class DropDownItemDisabledThemeTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    private void Use(Theme theme)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        ((FakeContext)_app.UIContext).ThemeEngine = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static Theme ThemeNamed(string name) => name switch
    {
        "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
        "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
        _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
    };

    private static string TextColorOf(DropDownItem row)
    {
        TreeLoop.Of(row);
        row.ApplyCurrentTheme();
        TreeLoop.Of(row);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(row);
        row.Measure(new Size<double>(200, 40));
        row.Arrange(new Rect(0, 0, 200, 40));
        return (row.GetTemplateChild("PART_ContentPresenter") as ContentPresenter)?.Foreground?.ToString();
    }

    [Test]
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void ARowThatCannotBeChosen_IsGrayed(string theme)
    {
        Use(ThemeNamed(theme));
        var offered = TextColorOf(new DropDownItem { Content = "Condition" });
        var refused = TextColorOf(new DropDownItem { Content = "Condition", IsEnabled = false });

        Assert.That(refused, Is.Not.Null.And.Not.EqualTo(offered));
    }
}
