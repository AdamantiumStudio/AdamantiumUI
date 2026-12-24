using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A badge and a progress ring in a row of a list, where the row has a text color and little height.</summary>
[TestFixture]
public class SmallMarksThemeTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    private Theme Use(string name)
    {
        Theme theme = name switch
        {
            "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
            "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
            _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
        };

        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(_app.ResourceManager, () => _app.Windows);
        _app.ThemeManager = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
        return theme;
    }

    private static void Lay(MeasurableUIComponent control)
    {
        TreeLoop.Of(control);
        control.ApplyCurrentTheme();
        for (var pass = 0; pass < 3; pass++)
        {
            WindowExtension.UpdateTree(control);
            TreeLoop.Flush(control);
            control.Measure(new Size<double>(400, 300));
            control.Arrange(new Rect(0, 0, 400, 300));
        }
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void ABadgesNumber_HasItsOwnColor_InARowThatHasAnother(string name)
    {
        var theme = Use(name);
        theme.ApplyVariant(ThemeVariant.Light);
        var badge = new Badge { Count = 3 };
        var list = new ListBox { Items = { new ListBoxItem { Content = badge } } };
        Lay(list);

        var number = badge.GetVisualDescendants().OfType<TextBlock>().First();

        Assert.That(number.Foreground, Is.SameAs(theme.AccentForegroundColor));
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void ARule_StopsShortOfTheEdges_UntilItsPaddingSaysOtherwise(string name)
    {
        Use(name);
        var menu = new Separator();
        var wide = new Separator { Padding = new Thickness(0) };
        var upright = new Separator { Orientation = Orientation.Vertical };
        var tall = new Separator { Orientation = Orientation.Vertical, Padding = new Thickness(0) };
        foreach (var rule in new[] { menu, wide, upright, tall }) Lay(rule);

        Assert.Multiple(() =>
        {
            Assert.That(RuleOf(menu).Width, Is.LessThan(400));
            Assert.That(RuleOf(wide).Width, Is.EqualTo(400));
            Assert.That(RuleOf(upright).Height, Is.EqualTo(296));
            Assert.That(RuleOf(tall).Height, Is.EqualTo(300));
        });
    }

    private static Rect RuleOf(Separator separator) =>
        separator.GetVisualDescendants().OfType<Adamantium.UI.Controls.Decorators.Border>().First().Bounds;

    // Over the corner of a button, it took the presses meant for the button.
    [Test]
    public void ABadge_LetsAPressThrough_UntilToldNotTo()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new Badge { Count = 3 }.IsHitTestVisible, Is.False);
            Assert.That(new Badge { Count = 3, IsHitTestVisible = true }.IsHitTestVisible, Is.True);
        });
    }

    [Test]
    public void ABadgesNumber_CanBeGivenAColor()
    {
        Use("Fluent");
        var badge = new Badge { Count = 3, Foreground = Brushes.Gold };
        Lay(badge);

        Assert.That(badge.GetVisualDescendants().OfType<TextBlock>().First().Foreground, Is.SameAs(Brushes.Gold));
    }

    [TestCase("Fluent", 48)]
    [TestCase("Graphite", 32)]
    [TestCase("MacOs", 48)]
    public void ARing_IsAsLargeAsTheThemeSays_OrAsItIsTold(string name, double size)
    {
        Use(name);
        var plain = new RingProgressBar { Value = 40 };
        var small = new RingProgressBar { Value = 40, Width = 20 };
        var low = new RingProgressBar { Value = 40, Height = 24 };
        foreach (var ring in new[] { plain, small, low }) Lay(ring);

        Assert.Multiple(() =>
        {
            Assert.That(plain.DesiredSize, Is.EqualTo(new Size<double>(size, size)));
            Assert.That(small.DesiredSize, Is.EqualTo(new Size<double>(20, 20)));
            Assert.That(low.DesiredSize, Is.EqualTo(new Size<double>(24, 24)));
        });
    }
}
