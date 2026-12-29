using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using NUnit.Framework;

namespace Adamantium.UITests;

// Measured with no limit, a grid asks for a size its stars, shared by their weights, hold their content in.
[TestFixture]
public class GridStarUnboundedTests
{
    private static Grid Columns(params ColumnDefinition[] columns)
    {
        var grid = new Grid();
        foreach (var column in columns)
        {
            grid.ColumnDefinitions.Add(column);
        }

        return grid;
    }

    private static ColumnDefinition Star(double weight = 1) => new() { Width = new GridLength(weight, GridUnitType.Star) };

    private static Border Cell(Grid grid, int column, double width)
    {
        var cell = new Border { Width = width, Height = 20 };
        Grid.SetColumn(cell, column);
        grid.Children.Add(cell);
        return cell;
    }

    private static void Lay(Grid grid)
    {
        grid.Measure(Size<double>.Infinity);
        grid.Arrange(new Rect(grid.DesiredSize));
    }

    [Test]
    public void AnEmptyStar_IsAsWideAsItsFellow_AndTheContentStaysInside()
    {
        var grid = Columns(Star(), new ColumnDefinition { Width = new GridLength(16) }, Star());
        var content = Cell(grid, 2, 130);

        Lay(grid);

        Assert.Multiple(() =>
        {
            Assert.That(grid.DesiredSize.Width, Is.EqualTo(276).Within(0.5));
            Assert.That(content.Bounds.X, Is.EqualTo(146).Within(0.5));
            Assert.That(content.Bounds.Right, Is.LessThanOrEqualTo(grid.RenderSize.Width + 0.5));
        });
    }

    [Test]
    public void StarsOfDifferentWeights_KeepTheirProportion()
    {
        var grid = Columns(Star(), Star(2));
        Cell(grid, 0, 50);
        Cell(grid, 1, 40);

        Lay(grid);

        Assert.That(grid.DesiredSize.Width, Is.EqualTo(150).Within(0.5));
    }

    [Test]
    public void AStarsOwnMinimum_DoesNotWidenTheOthers()
    {
        var floored = Star();
        floored.MinWidth = 100;
        var grid = Columns(floored, Star());
        Cell(grid, 1, 10);

        Lay(grid);

        Assert.That(grid.DesiredSize.Width, Is.EqualTo(110).Within(0.5));
    }

    [Test]
    public void AStarStoppedAtItsMaximum_AsksForNoMore()
    {
        var capped = Star();
        capped.MaxWidth = 30;
        var grid = Columns(capped, Star());
        Cell(grid, 1, 130);

        Lay(grid);

        Assert.That(grid.DesiredSize.Width, Is.EqualTo(160).Within(0.5));
    }

    [Test]
    public void Rows_AreSharedAsColumnsAre()
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var cell = new Border { Width = 20, Height = 60 };
        Grid.SetRow(cell, 1);
        grid.Children.Add(cell);

        Lay(grid);

        Assert.That(grid.DesiredSize.Height, Is.EqualTo(120).Within(0.5));
    }
}
