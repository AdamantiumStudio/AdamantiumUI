using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>
/// The search glass of a TextBox under each theme: before the text when the box is a search field, gone otherwise.
/// </summary>
[TestFixture]
public class TextBoxSearchIconThemeTests
{
    private FakeApp _app;
    private ThemeManager _themes;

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
        _themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = _themes;
        ((FakeContext)_app.UIContext).ThemeEngine = _themes;

        _themes.AddTheme(theme.Name, theme);
        _themes.SetTheme(theme);
    }

    private static TextBox Built(TextBox box)
    {
        TreeLoop.Of(box);
        box.ApplyCurrentTheme();
        TreeLoop.Of(box);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(box);
        TreeLoop.Flush(box);
        box.Measure(new Size<double>(240, 40));
        box.Arrange(new Rect(0, 0, 240, 40));
        return box;
    }

    private static Image SearchIcon(TextBox box) => box.GetTemplateChild("PART_SearchIcon") as Image;

    private static Theme MacOs() => new Adamantium.UI.Themes.MacOsTheme.MacOs();

    private static Theme Fluent() => new Adamantium.UI.Themes.FluentTheme.Fluent();

    private static Theme Graphite() => new Adamantium.UI.Themes.GraphiteTheme.Graphite();

    [Test]
    public void ItShowsOnlyOnASearchFieldUnderMacOs() => ShowsOnlyOnASearchField(MacOs());

    [Test]
    public void ItShowsOnlyOnASearchFieldUnderFluent() => ShowsOnlyOnASearchField(Fluent());

    [Test]
    public void ItShowsOnlyOnASearchFieldUnderGraphite() => ShowsOnlyOnASearchField(Graphite());

    private void ShowsOnlyOnASearchField(Theme theme)
    {
        Use(theme);
        var plain = Built(new TextBox());
        var search = Built(new TextBox { ShowsSearchIcon = true });

        Assert.Multiple(() =>
        {
            Assert.That(SearchIcon(search), Is.Not.Null, "the theme names the glass");
            Assert.That(SearchIcon(search).Visibility, Is.EqualTo(Visibility.Visible));
            Assert.That(SearchIcon(search).Source, Is.Not.Null, "the theme draws the glass");
            Assert.That(SearchIcon(plain).Visibility, Is.EqualTo(Visibility.Collapsed), "a box that did not ask for it");
        });
    }

    [Test]
    public void TheTextStartsPastTheGlassUnderMacOs() => TextStartsPastTheGlass(MacOs());

    [Test]
    public void TheTextStartsPastTheGlassUnderFluent() => TextStartsPastTheGlass(Fluent());

    [Test]
    public void TheTextStartsPastTheGlassUnderGraphite() => TextStartsPastTheGlass(Graphite());

    // The glass takes a column of its own: the text is not drawn under it.
    private void TextStartsPastTheGlass(Theme theme)
    {
        Use(theme);
        var box = Built(new TextBox { ShowsSearchIcon = true, Text = "terrain" });
        var glass = SearchIcon(box);
        var host = (IUIComponent)box.GetTemplateChild("PART_ContentHost");

        Assert.That(host.TranslatePoint(new Vector2<double>(0, 0), box).X,
            Is.GreaterThanOrEqualTo(glass.TranslatePoint(new Vector2<double>(0, 0), box).X + glass.RenderSize.Width));
    }
}
