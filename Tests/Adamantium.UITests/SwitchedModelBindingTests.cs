using Adamantium.UI.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>Elements shown another object move to it binding by binding: what the first of them does to a target is no
/// edit of the object the next one still holds.</summary>
[TestFixture]
public class SwitchedModelBindingTests
{
    // The minimum comes first, over the value still shown: cut to it, that value is neither object's.
    [Test]
    public void ABoundedValue_ShownForAnotherObject_IsWrittenToNeither()
    {
        var low = new SwitchedModel { Low = 24, High = 47 };
        var high = new SwitchedModel { Low = 48, High = 71 };
        var box = new NumericUpDown { DataContext = low };
        box.SetBinding("Minimum", new Binding(nameof(SwitchedModel.Low)));
        box.SetBinding("Value", new Binding(nameof(SwitchedModel.High)) { Mode = BindingMode.TwoWay });
        var window = new Window { Width = 200, Height = 100, Content = box };
        Settle(window);

        foreach (var shown in new[] { high, low, high })
        {
            box.DataContext = shown;
            Settle(window);

            Assert.That((box.Value, low.High, high.High), Is.EqualTo(((double?)shown.High, 47.0, 71.0)));
        }

        box.Value = 60;
        Assert.That((low.High, high.High), Is.EqualTo((47.0, 60.0)), "an edit is written to the one shown");
    }

    // The same with the object on the path to the value, not the context itself.
    [Test]
    public void ABoundedValue_WhoseOwnerIsReplacedOnThePath_IsWrittenToNeither()
    {
        var low = new SwitchedModel { Low = 24, High = 47 };
        var high = new SwitchedModel { Low = 48, High = 71 };
        var owner = new SwitchedModel { Shown = low };
        var box = new NumericUpDown { DataContext = owner };
        box.SetBinding("Minimum", new Binding("Shown.Low"));
        box.SetBinding("Value", new Binding("Shown.High") { Mode = BindingMode.TwoWay });
        var window = new Window { Width = 200, Height = 100, Content = box };
        Settle(window);

        foreach (var shown in new[] { high, low, high })
        {
            owner.Shown = shown;
            TreeLoop.Flush(box);
            Settle(window);

            Assert.That((box.Value, low.High, high.High), Is.EqualTo(((double?)shown.High, 47.0, 71.0)));
        }

        box.Value = 60;
        Assert.That((low.High, high.High), Is.EqualTo((47.0, 60.0)));
    }

    [Test]
    public void AListGivenAnotherObjectsItems_LeavesTheFirstOnesPick()
    {
        var first = new SwitchedModel { Names = ["a", "b"], Picked = "a" };
        var second = new SwitchedModel { Names = ["c", "d"], Picked = "c" };
        var list = new ListBox { DataContext = first };
        list.SetBinding("ItemsSource", new Binding(nameof(SwitchedModel.Names)));
        list.SetBinding("SelectedItem", new Binding(nameof(SwitchedModel.Picked)) { Mode = BindingMode.TwoWay });
        var window = new Window { Width = 200, Height = 100, Content = list };
        Settle(window);

        list.DataContext = second;
        Settle(window);

        Assert.That((first.Picked, second.Picked, list.SelectedItem), Is.EqualTo(("a", "c", (object)"c")));
    }

    private static void Settle(Window window)
    {
        for (var i = 0; i < 5; i++) WindowExtension.UpdateTree(window);
    }
}
