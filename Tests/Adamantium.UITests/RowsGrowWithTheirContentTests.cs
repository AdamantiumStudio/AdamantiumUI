using System.Collections.Generic;
using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Templates;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A list lays its rows out again when what they show gets its size later, as a picture does once it loads.
/// </summary>
[TestFixture]
public class RowsGrowWithTheirContentTests
{
    [Test]
    public void TheRowsOfAStack_StandByTheirNewHeight()
    {
        var (window, list, pictures) = ShowList(new StackPanel());

        foreach (var picture in pictures) picture.Height = 40;
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);

        Assert.That(RowsOf(list).Select(row => (row.Bounds.Y, row.Bounds.Height)),
            Is.EqualTo(new[] { (0.0, 40.0), (40.0, 40.0), (80.0, 40.0) }));
    }

    [Test]
    public void TheRowsOfAStack_AreLaidOutOnce_ForOneNewHeight()
    {
        var (window, _, pictures) = ShowList(new StackPanel());
        foreach (var picture in pictures) picture.Height = 40;
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        var before = MeasurableUIComponent.TotalMeasureCores;

        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);

        Assert.That(MeasurableUIComponent.TotalMeasureCores, Is.EqualTo(before), "settled");
    }

    [Test]
    public void TheCellsOfAWrapPanel_GrowToTheBiggestItem()
    {
        var (window, list, pictures) = ShowList(new WrapPanel());

        pictures[1].Width = 60;
        pictures[1].Height = 40;
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);

        Assert.That(RowsOf(list).Select(row => row.Bounds.X), Is.EqualTo(new[] { 0.0, 60, 120 }));
    }

    private static (Window Window, ItemsControl List, List<Border> Pictures) ShowList(Panel panel)
    {
        var pictures = new List<Border>();
        var list = new ItemsControl
        {
            ItemsSource = new[] { "a", "b", "c" },
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult { RootComponent = panel }),
            ItemTemplate = new DataTemplate(() =>
            {
                var picture = new Border { Width = 20, Height = 2 };
                pictures.Add(picture);
                return new TemplateResult { RootComponent = picture };
            }),
            Template = new ControlTemplate(() =>
            {
                var presenter = new ItemsPresenter();
                var result = new TemplateResult { RootComponent = presenter };
                result.RegisterName("PART_ItemsPresenter", presenter);
                return result;
            })
        };
        var window = new Window { Width = 400, Height = 300, Content = list };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        Assert.That(pictures, Has.Count.EqualTo(3), "a picture in every row");
        return (window, list, pictures);
    }

    private static IEnumerable<IUIComponent> RowsOf(ItemsControl list) =>
        Enumerable.Range(0, 3).Select(index => list.ItemContainerGenerator.ContainerFromIndex(index));
}
