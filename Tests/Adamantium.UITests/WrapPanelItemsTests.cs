using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A list of tags: a wrap panel that does not virtualize gives each item its own size, as it does its children.
/// </summary>
[TestFixture]
public class WrapPanelItemsTests
{
    private static readonly ControlTemplate Presenter = new(() =>
    {
        var presenter = new ItemsPresenter();
        var result = new TemplateResult { RootComponent = presenter };
        result.RegisterName("PART_ItemsPresenter", presenter);
        return result;
    });

    private static ItemsControl Tags(bool virtualizes, params double[] widths)
    {
        var list = new ItemsControl
        {
            Template = Presenter,
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
            {
                RootComponent = new WrapPanel { IsVirtualizing = virtualizes, ItemSpacing = 10, WrapSpacing = 5 }
            })
        };
        foreach (var width in widths) list.Items.Add(new Border { Width = width, Height = 20 });
        Lay(list);
        return list;
    }

    private static void Lay(ItemsControl list)
    {
        TreeLoop.Of(list);
        for (var pass = 0; pass < 3; pass++)
        {
            WindowExtension.UpdateTree(list);
            TreeLoop.Flush(list);
            list.Measure(new Size<double>(200, 300));
            list.Arrange(new Rect(0, 0, 200, 300));
        }
    }

    private static Vector2<double>[] Places(ItemsControl list) =>
        [.. Enumerable.Range(0, list.Items.Count).Select(at => list.ItemContainerGenerator.ContainerFromIndex(at).Bounds)
            .Select(bounds => new Vector2<double>(bounds.X, bounds.Y))];

    [Test]
    public void EachItem_IsOfItsOwnSize_WithTheGapsBetween()
    {
        var list = Tags(false, 50, 80, 90, 30);

        Assert.That(Places(list), Is.EqualTo(new Vector2<double>[] { new(0, 0), new(60, 0), new(0, 25), new(100, 25) }));
    }

    [Test]
    public void AnItemAddedAndTakenOut_MovesTheRest()
    {
        var list = Tags(false, 50, 80, 90);

        list.Items.RemoveAt(0);
        list.Items.Add(new Border { Width = 15, Height = 20 });
        Lay(list);

        Assert.That(Places(list), Is.EqualTo(new Vector2<double>[] { new(0, 0), new(90, 0), new(0, 25) }));
    }

    [Test]
    public void AnItemsPlace_IsTold_ForScrollingToIt()
    {
        var list = Tags(false, 50, 80, 90, 30);
        var panel = (WrapPanel)list.ItemsHostPanel;

        Assert.Multiple(() =>
        {
            Assert.That(panel.TryGetItemRect(3, out var rect), Is.True);
            Assert.That(rect, Is.EqualTo(new Rect(100, 25, 30, 20)));
            Assert.That(panel.TryGetItemRect(9, out _), Is.False);
        });
    }

    // Virtualized, every item is in a cell of one size, as large as the largest: the place of any is then known.
    [Test]
    public void Virtualized_TheItemsStandInCells()
    {
        var list = Tags(true, 50, 80, 90, 30);

        Assert.That(Places(list), Is.EqualTo(new Vector2<double>[] { new(0, 0), new(90, 0), new(0, 20), new(90, 20) }));
    }
}
