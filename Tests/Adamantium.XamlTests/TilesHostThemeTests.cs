using System.Linq;
using System.Threading.Tasks;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A board told only how many tiles stand in a row shares its height among as many rows as they take.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class TilesHostThemeTests<TTheme> where TTheme : Theme, new()
{
    [Test]
    public async Task WithColumnsAlone_TheTilesFillTheBoard()
    {
        HeadlessApplication.Start<TTheme>();
        var board = new TilesHost { Columns = 4, Width = 400, Height = 300 };
        for (var i = 0; i < 9; i++) board.Items.Add(new FlipTile());
        await using var session = AutomationSession.InProcess(
            new Window { Width = 500, Height = 400, ClientWidth = 500, ClientHeight = 400, Content = board });

        await session.WaitForIdleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(board.RowCount, Is.EqualTo(3));
            Assert.That(board.ColumnCount, Is.EqualTo(4));
            Assert.That(board.Items.Cast<FlipTile>().Select(t => t.RenderSize.Height), Is.All.InRange(80, 100));
        });
    }

    [Test]
    public void TheShape_FollowsTheTiles()
    {
        var board = new TilesHost { Rows = 2 };
        for (var i = 0; i < 5; i++) board.Items.Add(new FlipTile());
        var first = board.ColumnCount;

        board.Items.RemoveAt(4);

        Assert.That(first, Is.EqualTo(3));
        Assert.That(board.ColumnCount, Is.EqualTo(2));
    }
}
