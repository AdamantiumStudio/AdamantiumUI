using System;
using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A centered name under a tile's picture, in a list of tiles of a set size: measured unbounded, laid in its tile.</summary>
[TestFixture]
public class TileNameTrimTests
{
    private const double Cell = 104;
    private const string LongName = "Красная звезда.ascene";
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    // Too long for its tile, a trimmed name is cut to the tile and ends in an ellipsis: it does not run over the next.
    [TestCase(TextTrimming.CharEllipses)]
    [TestCase(TextTrimming.WordEllipses)]
    public void ALongTrimmedName_IsCutToItsTile(TextTrimming trimming)
    {
        var row = Laid(() => Centered(new TextBlock { Text = LongName, TextTrimming = trimming }));
        var name = Find<TextBlock>(row);

        AssertWithinTheTile(row, name);
        Assert.That(name.Layout.GetTextData().Any(glyph => glyph.PositionInString < 0), Is.True, "an ellipsis");
    }

    // A wrapping name breaks onto lines within the tile.
    [Test]
    public void ALongWrappingName_WrapsWithinItsTile()
    {
        var row = Laid(() => Centered(new TextBlock { Text = LongName, TextWrapping = TextWrapping.WrapByWords }));
        var name = Find<TextBlock>(row);

        AssertWithinTheTile(row, name);
        Assert.That(name.Layout.LineCount, Is.GreaterThan(1), "on more than one line");
    }

    // Centered in a border of its own, the trimmed name is cut to the tile all the same.
    [Test]
    public void ATrimmedNameInACenteredBorder_IsCutToItsTile()
    {
        var row = Laid(() => Centered(new Border
        {
            Child = new TextBlock { Text = LongName, TextTrimming = TextTrimming.CharEllipses }
        }));

        AssertWithinTheTile(row, (IUIComponent)Find<StackPanel>(row).Children[1]);
        Assert.That(Find<TextBlock>(row).Layout.GetTextData().Any(glyph => glyph.PositionInString < 0), Is.True,
            "an ellipsis");
    }

    private static MeasurableUIComponent Centered(MeasurableUIComponent name)
    {
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.Margin = new Thickness(0, 4, 0, 0);
        return name;
    }

    private static void AssertWithinTheTile(IUIComponent row, IUIComponent name)
    {
        var left = name.TransformBoundsToVisual(row).X;
        Assert.Multiple(() =>
        {
            Assert.That(left, Is.GreaterThanOrEqualTo(0), "not out over the tile before it");
            Assert.That(left + name.Bounds.Width, Is.LessThanOrEqualTo(Cell + 0.5), "not out over the next");
        });
    }

    private IUIComponent Laid(Func<MeasurableUIComponent> name)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        ITheme theme = new Fluent();
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);

        var list = new ListBox
        {
            ItemsSource = new object[] { 0, 1 }.ToList(),
            ItemTemplate = new DataTemplate(() =>
            {
                var tile = new StackPanel { Margin = new Thickness(4) };
                tile.Children.Add(new Border { Width = 80, Height = 80, HorizontalAlignment = HorizontalAlignment.Center });
                tile.Children.Add(name());
                return new TemplateResult { RootComponent = tile };
            }),
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
            {
                RootComponent = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = Cell, ItemHeight = 120 }
            })
        };
        TreeLoop.Of(list);
        list.ApplyCurrentTheme();
        TreeLoop.Of(list);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(list);
        TreeLoop.Flush(list);
        list.Measure(new Size<double>(800, 600));
        list.Arrange(new Rect(0, 0, 800, 600));
        return (IUIComponent)list.ItemContainerGenerator.ContainerFromIndex(0);
    }

    private static T Find<T>(IUIComponent node) where T : class
    {
        foreach (var child in node.VisualChildren.OfType<IUIComponent>())
        {
            if (child is T found)
                return found;
            if (Find<T>(child) is { } deeper)
                return deeper;
        }

        return null;
    }
}
