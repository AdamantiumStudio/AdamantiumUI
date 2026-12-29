using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>In every theme a view not self-hit-testable is so with what its template draws round its content.</summary>
[TestFixture]
public class SelfHitTestThemeTests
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
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static Theme ThemeNamed(string name) => name switch
    {
        "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
        "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
        _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
    };

    [Test]
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void AViewNotSelfHitTestable_LetsTheMouseThroughItsTemplateToo(string theme)
    {
        Use(ThemeNamed(theme));
        var button = new Button
        {
            Width = 100, Height = 40,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
        };
        var view = new View { IsSelfHitTestVisible = false, Content = button };
        TreeLoop.Of(view);
        view.ApplyCurrentTheme();
        TreeLoop.Flush(view);
        view.Measure(new Size<double>(400, 300));
        view.Arrange(new Rect(0, 0, 400, 300));

        var over = (IUIComponent)view.HitTest(new Vector2<double>(20, 20));

        Assert.Multiple(() =>
        {
            Assert.That(view.Template, Is.Not.Null);
            Assert.That(view.HitTest(new Vector2<double>(300, 200)), Is.Null, "beside the button");
            Assert.That(over.GetVisualAncestors(), Does.Contain(button));
        });
    }
}
