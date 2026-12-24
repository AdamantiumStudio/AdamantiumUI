using System.Linq;
using System.Threading.Tasks;
using Adamantium.Core.Collections;
using Adamantium.Mathematics;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Extensions;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>What follows its end shows new items as they come while it is shown to the end, and stays where it was
/// scrolled back to.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class FollowsEndTests<TTheme> where TTheme : Theme, new()
{
    private TrackingCollection<string> _lines;

    [SetUp]
    public void Fresh()
    {
        HeadlessApplication.Start<TTheme>();
        _lines = new TrackingCollection<string>();
        Say(30);
    }

    [Test]
    public Task AListBox_FollowsItsEnd() => Follows(new ListBox());

    [Test]
    public Task AnItemsControl_FollowsItsEnd() => Follows(new ItemsControl());

    [Test]
    public Task AnItemsControlOfUnlikeRows_FollowsItsEnd() => Follows(new ItemsControl
    {
        ItemsPanel = new ItemsPanelTemplate(() =>
            new TemplateResult { RootComponent = new StackPanel { IsVirtualizing = false } })
    });

    [Test]
    public async Task PlainContent_FollowsItsEnd()
    {
        var content = new Border { Height = 500 };
        var viewer = new ScrollViewer { Content = content, FollowsEnd = true };
        await using var session = Show(viewer);
        await session.WaitForIdleAsync();
        var opened = Left(viewer);

        content.Height = 900;
        await session.WaitForIdleAsync();
        var grown = Left(viewer);
        viewer.SetScrollOffset(new Vector2<double>(0, 100));
        content.Height = 1500;
        await session.WaitForIdleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(opened, Is.Zero.Within(1));
            Assert.That(grown, Is.Zero.Within(1));
            Assert.That(viewer.ScrollOffset.Y, Is.EqualTo(100).Within(1), "scrolled back, it stays");
        });
    }

    [Test]
    public async Task AList_StaysAtItsTop_UnlessItIsAsked()
    {
        var list = new ListBox { ItemsSource = _lines };
        await using var session = Show(list);
        await session.WaitForIdleAsync();
        Say(5);
        await session.WaitForIdleAsync();

        Assert.That(ViewerOf(list).ScrollOffset.Y, Is.Zero);
    }

    private async Task Follows(ItemsControl list)
    {
        list.ItemsSource = _lines;
        ScrollViewer.SetFollowsEnd(list, true);
        await using var session = Show(list);
        await session.WaitForIdleAsync();
        var viewer = ViewerOf(list);
        var opened = Left(viewer);

        Say(3);
        await session.WaitForIdleAsync();
        var said = Left(viewer);
        var last = IsShown(list, _lines[^1]);

        viewer.SetScrollOffset(new Vector2<double>(0, 40));
        await session.WaitForIdleAsync();
        Say(3);
        await session.WaitForIdleAsync();
        var back = viewer.ScrollOffset.Y;

        viewer.ScrollToVerticalEdge(false);
        AnimationTime.Pass(0.05);
        var onTheWay = Left(viewer);
        Say(1);
        await session.WaitForIdleAsync();
        AnimationTime.Pass(0.5);
        AnimationTime.Pass(0.5);
        await session.WaitForIdleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(viewer.ExtentSize.Height, Is.GreaterThan(viewer.ViewportSize.Height * 2), "there is where to scroll");
            Assert.That(opened, Is.Zero.Within(1), "it opens at the end");
            Assert.That(said, Is.Zero.Within(1), "it follows what comes");
            Assert.That(last, Is.True, "the last line is on the screen");
            Assert.That(back, Is.EqualTo(40).Within(1), "scrolled back, it stays there");
            Assert.That(onTheWay, Is.GreaterThan(20), "still gliding to the end as a line comes");
            Assert.That(Left(viewer), Is.Zero.Within(1), "and it glides to the end there is now");
        });
    }

    private void Say(int count)
    {
        for (var i = 0; i < count; i++) _lines.Add($"Line {_lines.Count + 1}");
    }

    private static double Left(ScrollViewer viewer) =>
        viewer.ExtentSize.Height - viewer.ViewportSize.Height - viewer.ScrollOffset.Y;

    private static bool IsShown(ItemsControl list, object item)
    {
        var index = list.Items.IndexOf(item);
        if (list.ItemContainerGenerator.ContainerFromIndex(index) is not IUIComponent row) return false;

        var viewer = ViewerOf(list);
        var top = row.WorldTransform.M42 - viewer.WorldTransform.M42;
        return top > -1 && top + row.RenderSize.Height <= viewer.RenderSize.Height + 1;
    }

    private static ScrollViewer ViewerOf(IUIComponent root) =>
        root.GetVisualDescendants().OfType<ScrollViewer>().First();

    private static AutomationSession Show(IUIComponent content) => AutomationSession.InProcess(
        new Window { Width = 300, Height = 200, ClientWidth = 300, ClientHeight = 200, Content = content });
}
