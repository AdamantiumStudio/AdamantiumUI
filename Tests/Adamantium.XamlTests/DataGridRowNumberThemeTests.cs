using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.DataGrid;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The strip of row numbers in each theme, grown as longer numbers come into sight: none is cut, and every row
/// stands under its columns' headers.</summary>
[TestFixture]
public class DataGridRowNumberThemeTests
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
    public void TheStripGrown_NoNumberIsCut_AndTheRowsStandInLine(string theme)
    {
        Use(theme);
        var grid = new TreeDataGrid
        {
            ItemsSource = Enumerable.Range(0, 1000).Select(number => $"Star {number}").ToArray(), ShowRowNumbers = true
        };
        grid.Columns.Add(new DataGridTextColumn { Header = "Star", Binding = new Binding("Length") });

        TreeLoop.Of(grid);
        grid.ApplyCurrentTheme();
        TreeLoop.Of(grid);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(grid);
        Lay(grid);

        // Past the hundredth row the numbers are a digit longer.
        grid.ScrollIntoView(97);
        Lay(grid);
        grid.ScrollIntoView(104);
        Lay(grid);

        var rows = grid.GetVisualDescendants().OfType<DataGridRow>().Where(row => row.Visibility == Visibility.Visible)
            .ToList();
        var numbers = rows.Select(row => row.GetVisualDescendants().OfType<DataGridRowHeader>().Single()).ToList();
        Assert.That(numbers.Select(number => number.Number), Does.Contain(99).And.Contain(100));
        Assert.Multiple(() =>
        {
            foreach (var number in numbers)
            {
                Assert.That(number.Bounds.Width, Is.EqualTo(grid.RowNumberWidth).Within(0.01), $"row {number.Number}");
            }

            var firstCells = rows.Select(row => row.GetVisualDescendants().OfType<DataGridCell>().First().Bounds.X);
            Assert.That(firstCells.Distinct().Count(), Is.EqualTo(1), "the first column stands in one line");
        });
    }

    // A style that arrives after the numbers were first measured, and one that enlarges them later, widens the strip too.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void NumbersGrownWhereTheyStand_WidenTheStrip(string theme)
    {
        Use(theme);
        var grid = new TreeDataGrid
        {
            ItemsSource = Enumerable.Range(1, 1000).Select(number => $"Star {number}").ToArray(), ShowRowNumbers = true
        };
        grid.Columns.Add(new DataGridTextColumn
        {
            Header = "Star", Binding = new Binding("Length"), Width = new GridLength(1, GridUnitType.Star)
        });
        var window = LayInWindow(grid);

        var numbers = grid.GetVisualDescendants().OfType<DataGridRow>().Where(row => row.Visibility == Visibility.Visible)
            .Select(row => row.GetVisualDescendants().OfType<DataGridRowHeader>().Single()).ToList();
        Assert.That(numbers.Select(number => number.Number), Does.Contain(9).And.Contain(10));

        var before = grid.RowNumberWidth;
        foreach (var number in numbers)
        {
            number.FontSize *= 2;
        }

        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);

        Assert.That(grid.RowNumberWidth, Is.GreaterThan(before + 5));
        Assert.Multiple(() =>
        {
            foreach (var number in numbers)
            {
                Assert.That(number.Bounds.Width, Is.EqualTo(grid.RowNumberWidth).Within(0.01), $"row {number.Number}");
            }
        });
    }

    // A column of a star's width takes what is left beside the strip: with it the rows are as wide as the view, not wider.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void AStarColumn_LeavesTheStripItsRoom(string theme)
    {
        Use(theme);
        var grid = new TreeDataGrid { ItemsSource = new[] { "Vega", "Altair" }, ShowRowNumbers = true };
        grid.Columns.Add(new DataGridTextColumn
        {
            Header = "Star", Binding = new Binding("Length"), Width = new GridLength(1, GridUnitType.Star)
        });
        TreeLoop.Of(grid);
        grid.ApplyCurrentTheme();
        TreeLoop.Of(grid);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(grid);
        Lay(grid);

        Assert.That(grid.RowNumberWidth, Is.GreaterThan(0));
        Assert.That(grid.ColumnsWidth, Is.InRange(560, 600));
    }

    // A bar that takes a strip beside the rows narrows the star after they were laid out: nothing is left to scroll across.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void AStarColumnBesideTheBar_LeavesNothingToScrollAcross(string theme)
    {
        Use(theme);
        var grid = new TreeDataGrid
        {
            ItemsSource = Enumerable.Range(1, 1000).Select(number => $"Star {number}").ToArray(), ShowRowNumbers = true
        };
        grid.Columns.Add(new DataGridTextColumn
        {
            Header = "Star", Binding = new Binding("Length"), Width = new GridLength(1, GridUnitType.Star)
        });
        LayInWindow(grid);

        var scroller = grid.GetVisualDescendants().OfType<ScrollViewer>()
            .Single(viewer => viewer.Name == "PART_ScrollHost");
        var rows = grid.GetVisualDescendants().OfType<DataGridRowsPresenter>().Single();
        Assert.That(scroller.ViewportSize.Width, Is.GreaterThan(500));
        Assert.That(rows.Extent.Width, Is.LessThanOrEqualTo(scroller.ViewportSize.Width + 0.01));
    }

    // The height the application changes is that of the rows in sight too, and of the length they scroll by.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void TheRowHeightChanged_IsTheRowsInSightAsWell(string theme)
    {
        Use(theme);
        var grid = new TreeDataGrid
        {
            ItemsSource = Enumerable.Range(1, 100).Select(number => $"Star {number}").ToArray(), RowHeight = 24
        };
        grid.Columns.Add(new DataGridTextColumn { Header = "Star", Binding = new Binding("Length") });
        var window = LayInWindow(grid);

        grid.RowHeight = 40;
        for (var pass = 0; pass < 3; pass++)
        {
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        }

        var rows = grid.GetVisualDescendants().OfType<DataGridRow>().Where(row => row.Visibility == Visibility.Visible)
            .ToList();
        Assert.That(rows, Is.Not.Empty);
        Assert.That(rows.Select(row => row.Bounds.Height), Is.All.EqualTo(40).Within(0.5));
        Assert.That(grid.GetVisualDescendants().OfType<DataGridRowsPresenter>().Single().Extent.Height,
            Is.EqualTo(4000).Within(1));
    }

    private static Border LayInWindow(TreeDataGrid grid)
    {
        var host = new Border { Width = 600, Height = 300, Child = grid };
        TreeLoop.Of(host);
        grid.ApplyCurrentTheme();
        for (var pass = 0; pass < 4; pass++)
        {
            TreeLoop.Flush(host);
            host.Measure(new Size<double>(600, 300));
            host.Arrange(new Rect(0, 0, 600, 300));
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(host);
        }

        return host;
    }

    private static void Lay(TreeDataGrid grid)
    {
        for (var pass = 0; pass < 3; pass++)
        {
            TreeLoop.Flush(grid);
            grid.Measure(new Size<double>(600, 500));
            grid.Arrange(new Rect(0, 0, 600, 500));
        }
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
}
