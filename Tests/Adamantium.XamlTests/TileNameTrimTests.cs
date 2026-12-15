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

/// <summary>A name under a tile's picture, centered and trimmed, in a list of tiles of a set size.</summary>
[TestFixture]
public class TileNameTrimTests
{
    private const double Cell = 104;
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
                tile.Children.Add(new TextBlock
                {
                    Text = "Красная звезда.ascene", TextTrimming = trimming,
                    HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0)
                });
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

        var row = (IUIComponent)list.ItemContainerGenerator.ContainerFromIndex(0);
        var name = Find<TextBlock>(row);
        var tilePanel = Find<StackPanel>(row);
        var left = name.TransformBoundsToVisual(row).X;
        Assert.Multiple(() =>
        {
            Assert.That(name.Bounds.Width, Is.LessThanOrEqualTo(tilePanel.Bounds.Width + 0.5), "cut to the tile");
            Assert.That(left, Is.GreaterThanOrEqualTo(0), "not out over the tile before it");
            Assert.That(left + name.Bounds.Width, Is.LessThanOrEqualTo(Cell + 0.5), "not out over the next");
            Assert.That(name.Layout.GetTextData().Any(glyph => glyph.PositionInString < 0), Is.True, "an ellipsis");
        });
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
