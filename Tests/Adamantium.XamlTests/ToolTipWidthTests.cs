using System.Linq;
using System.Reflection;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>How wide a tooltip's card grows: a long text goes on in new lines instead of across the screen.</summary>
[TestFixture]
public class ToolTipWidthTests
{
    private const string Long = "The airlock opens only once the pressure on both of its sides is the same, " +
                                "which takes about two minutes, and only while nobody stands in it without a suit.";

    private FakeApp _app;
    private ToolTips _tips;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [TearDown]
    public void PutAway()
    {
        typeof(ToolTips).GetMethod("Hide", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(_tips, null);
        TreeLoop.Animations.Reset();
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
        _app.Windows = [];
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(_app.ResourceManager, () => _app.Windows);
        _app.ThemeManager = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private ToolTip Show(object tip, double? maxWidth = null)
    {
        var owner = new Button { Content = "Open" };
        ToolTipService.SetToolTip(owner, tip);
        if (maxWidth is { } width)
        {
            ToolTipService.SetMaxWidth(owner, width);
        }

        var window = new Window { Width = 900, Height = 600, Content = owner, UIContext = _app.UIContext };
        _tips = window.PopupLayer.ToolTips;
        for (var pass = 0; pass < 4; pass++)
        {
            TreeLoop.Of(window);
            WindowExtension.UpdateTree(window);
            TreeLoop.Flush(window);
        }

        return ShowOver(owner, window);
    }

    private ToolTip ShowOver(Button owner, Window window)
    {
        typeof(ToolTips).GetMethod("Show", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(_tips, [owner]);
        window.PopupLayer.UpdateLayout(new Size<double>(900, 600));
        return (ToolTip)typeof(ToolTips).GetField("_toolTip", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(_tips);
    }

    private static TextBlock TextOf(ToolTip card) => card.GetVisualDescendants().OfType<TextBlock>().First();

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void ALongText_WrapsAtTheThemesWidth_AndAShortOneIsAsWideAsItIs(string theme)
    {
        Use(theme);

        var card = Show(Long);
        var wide = card.ActualWidth;
        var high = TextOf(card).ActualHeight;
        PutAway();
        var small = Show("Open");

        Assert.Multiple(() =>
        {
            Assert.That(wide, Is.InRange(240, 320));
            Assert.That(high, Is.GreaterThan(TextOf(small).ActualHeight * 1.9), "it goes on in new lines");
            Assert.That(small.ActualWidth, Is.LessThan(80));
        });
    }

    [Test]
    public void AnElementsOwnWidth_TakesThePlaceOfTheThemes()
    {
        Use("Fluent");

        var narrow = Show(Long, 160).ActualWidth;
        PutAway();
        var wide = Show(Long, 600).ActualWidth;

        Assert.Multiple(() =>
        {
            Assert.That(narrow, Is.InRange(100, 160));
            Assert.That(wide, Is.InRange(400, 600));
        });
    }

    // A path has no spaces to wrap at.
    [Test]
    public void AWordLongerThanTheCard_StaysInIt()
    {
        Use("Fluent");

        var card = Show("/stations/halden/bays/four/airlocks/inner/sensors/pressure/2412/readings/latest.log");

        Assert.Multiple(() =>
        {
            Assert.That(card.ActualWidth, Is.LessThanOrEqualTo(320));
            Assert.That(TextOf(card).DesiredSize.Width, Is.LessThanOrEqualTo(320));
        });
    }

    [Test]
    public void ACardMadeOfElements_IsAsWideAsItAsks_UntilItIsToldOtherwise()
    {
        Use("Fluent");

        var free = Show(new Border { Width = 500, Height = 20 }).ActualWidth;
        PutAway();
        var told = Show(new Border { MinWidth = 100, Height = 20 }, 200).ActualWidth;

        Assert.Multiple(() =>
        {
            Assert.That(free, Is.GreaterThan(500));
            Assert.That(told, Is.LessThanOrEqualTo(200));
        });
    }

    [Test]
    public void AWidthSetOnAPanel_HoldsForTheTextsInside_AndOneElementCanHaveItsOwn()
    {
        Use("Fluent");
        var plain = new Button { Content = "1" };
        var own = new Button { Content = "2" };
        var themed = new Button { Content = "3" };
        var card = new Button { Content = "4" };
        foreach (var button in new[] { plain, own, themed }) ToolTipService.SetToolTip(button, Long);
        ToolTipService.SetToolTip(card, new Border { Width = 500, Height = 20 });
        ToolTipService.SetMaxWidth(own, 500);
        ToolTipService.SetMaxWidth(themed, double.NaN);
        var panel = new Adamantium.UI.Controls.Panels.StackPanel { Children = { plain, own, themed, card } };
        ToolTipService.SetMaxWidth(panel, 160);
        var window = new Window { Width = 900, Height = 600, Content = panel, UIContext = _app.UIContext };
        _tips = window.PopupLayer.ToolTips;
        TreeLoop.Of(window);
        WindowExtension.UpdateTree(window);
        TreeLoop.Flush(window);

        Assert.Multiple(() =>
        {
            Assert.That(ShowOver(plain, window).ActualWidth, Is.InRange(100, 160));
            Assert.That(ShowOver(own, window).ActualWidth, Is.InRange(330, 500));
            Assert.That(ShowOver(themed, window).ActualWidth, Is.InRange(240, 320), "NaN asks the theme again");
            Assert.That(ShowOver(card, window).ActualWidth, Is.GreaterThan(500), "a card of elements is not cut");
        });
    }

    // The window has one card for all its tips: the width of one must not stay for the next.
    [Test]
    public void TheNextTip_IsNotAsWideAsTheLast()
    {
        Use("Fluent");
        var first = new Button { Content = "1" };
        var second = new Button { Content = "2" };
        ToolTipService.SetToolTip(first, Long);
        ToolTipService.SetMaxWidth(first, 120);
        ToolTipService.SetToolTip(second, Long);
        var window = new Window
        {
            Width = 900, Height = 600, UIContext = _app.UIContext,
            Content = new Adamantium.UI.Controls.Panels.StackPanel { Children = { first, second } }
        };
        _tips = window.PopupLayer.ToolTips;
        TreeLoop.Of(window);
        WindowExtension.UpdateTree(window);
        TreeLoop.Flush(window);

        var narrow = ShowOver(first, window).ActualWidth;
        var next = ShowOver(second, window).ActualWidth;

        Assert.Multiple(() =>
        {
            Assert.That(narrow, Is.LessThanOrEqualTo(120));
            Assert.That(next, Is.GreaterThan(240));
        });
    }
}
