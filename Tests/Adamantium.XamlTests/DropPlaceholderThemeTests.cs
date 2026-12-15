using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;
using System.Linq;

namespace Adamantium.XamlTests;

/// <summary>Where a dragged item will land in a list, the gap the list opens shows the theme's dashed outline.</summary>
[TestFixture]
public class DropPlaceholderThemeTests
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
    public void AListBoxsGap_ShowsTheDashedOutline(string name)
    {
        Use(name);
        var list = new ListBox { Width = 200, Height = 200 };
        list.Items.Add("pear");
        list.Items.Add("plum");
        Lay(list);

        Assert.That(list.DropPlaceholderTemplate, Is.Not.Null, "the theme gives the list its gap's outline");
        ((VirtualizingPanel)list.ItemsHostPanel).DropGapIndex = 1;
        Lay(list);

        var outline = list.ItemsHostPanel.VisualChildren.OfType<Adamantium.UI.Controls.Shapes.Rectangle>().SingleOrDefault();
        Assert.That(outline, Is.Not.Null, "the gap holds the outline");
        Assert.That(outline.StrokeDashArray, Is.Not.Empty, "dashed");
        Assert.That(outline.StrokeThickness, Is.GreaterThan(0), "a line one can see");
        Assert.That(outline.Stroke, Is.InstanceOf<SolidColorBrush>(), "in a colour");
        Assert.That(((SolidColorBrush)outline.Stroke).Color.A, Is.GreaterThan(0), "the theme's accent, seen");
        Assert.That(outline.RenderSize.Width * outline.RenderSize.Height, Is.GreaterThan(0), "round the gap");
        Assert.That(outline.Visibility, Is.EqualTo(Visibility.Visible));
    }

    private void Use(string name)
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
    }

    private static void Lay(ListBox list)
    {
        TreeLoop.Of(list);
        list.ApplyCurrentTheme();
        TreeLoop.Of(list);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(list);
        TreeLoop.Flush(list);
        list.Measure(new Size<double>(200, 200));
        list.Arrange(new Rect(0, 0, 200, 200));
    }
}
