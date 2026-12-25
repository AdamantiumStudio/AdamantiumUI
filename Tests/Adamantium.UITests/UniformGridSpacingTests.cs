using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>In a place smaller than the gaps between its cells a uniform grid has cells of no size; it threw, its cells
/// being less than nothing.</summary>
[TestFixture]
public class UniformGridSpacingTests
{
    [Test]
    public void APlaceSmallerThanTheGaps_LeavesCellsOfNoSize()
    {
        var grid = new UniformGrid { Columns = 2, ColumnSpacing = 12, RowSpacing = 12 };
        for (var at = 0; at < 4; at++) grid.Children.Add(new Border { Child = new Border { Height = 20 } });

        Assert.DoesNotThrow(() =>
        {
            grid.Measure(new Size<double>(1, 1));
            grid.Arrange(new Rect(0, 0, 1, 1));
        });
        Assert.That(grid.CellSize, Is.EqualTo(new Size<double>(0, 0)));
    }
}
