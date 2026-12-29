using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A collapsed child is not there for a uniform grid: it takes no cell and leaves no hole.</summary>
[TestFixture]
public class UniformGridCollapsedTests
{
    [Test]
    public void ACollapsedChild_LeavesItsCellToTheNext()
    {
        var grid = new UniformGrid { Columns = 2 };
        for (var at = 0; at < 5; at++) grid.Children.Add(new Border());
        grid.Children[1].Visibility = Visibility.Collapsed;

        grid.Measure(new Size<double>(100, 100));
        grid.Arrange(new Rect(0, 0, 100, 40));

        Assert.Multiple(() =>
        {
            Assert.That(grid.EffectiveRows, Is.EqualTo(2));
            Assert.That(grid.CellSize, Is.EqualTo(new Size<double>(50, 20)));
            Assert.That(grid.Children.Skip(2).Select(child => child.Bounds.Y), Is.EqualTo(new[] { 0.0, 20.0, 20.0 }));
        });
    }

    [Test]
    public void OneRow_IsSharedByThoseShown()
    {
        var grid = new UniformGrid { Rows = 1 };
        for (var at = 0; at < 3; at++) grid.Children.Add(new Border());
        grid.Children[2].Visibility = Visibility.Collapsed;

        grid.Measure(new Size<double>(100, 100));
        grid.Arrange(new Rect(0, 0, 100, 40));

        Assert.That(grid.CellSize.Width, Is.EqualTo(50));
    }
}
