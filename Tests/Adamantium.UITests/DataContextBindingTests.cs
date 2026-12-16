using System.ComponentModel;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A binding ON DataContext - a panel showing the item picked in a list - reads the context the element stands
/// in, the parent's. Read from the element itself, it read back its own answer on the next refresh and broke: the panel
/// stayed on the first item.</summary>
[TestFixture]
public class DataContextBindingTests
{
    private sealed class Item
    {
        public string Name { get; init; }
    }

    private sealed class Shell : INotifyPropertyChanged
    {
        private Item _picked;

        public Item Picked
        {
            get => _picked;
            set
            {
                _picked = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Picked)));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    private static (Border Panel, StackPanel Parent, Window Window) Bound(Shell shell)
    {
        var panel = new Border();
        panel.SetBinding("DataContext", new Binding(nameof(Shell.Picked)) { IsImmediate = true });
        var parent = new StackPanel { DataContext = shell };
        parent.Children.Add(panel);
        var window = new Window { Width = 200, Height = 100, Content = parent };
        Settle(window);
        return (panel, parent, window);
    }

    private static void Settle(Window window)
    {
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(window);
        }
    }

    [Test]
    public void ABindingOnDataContext_FollowsThePick()
    {
        var first = new Item { Name = "first" };
        var second = new Item { Name = "second" };
        var shell = new Shell { Picked = first };
        var (panel, _, window) = Bound(shell);
        Assert.That(panel.DataContext, Is.SameAs(first), "precondition: the first pick is shown");

        shell.Picked = second;
        Settle(window);

        Assert.That(panel.DataContext, Is.SameAs(second));
    }

    // Its children read the parent's context too, and follow it: not the element's own, which they are making.
    [Test]
    public void AMultiBindingOnDataContext_ReadsAndFollowsTheParentsContext()
    {
        var first = new Item { Name = "first" };
        var shell = new Shell { Picked = first };
        var panel = new Border();
        var multi = new MultiBinding { Converter = new PickedOf(), IsImmediate = true };
        multi.Bindings.Add(new Binding());
        multi.Bindings.Add(new Binding(nameof(Shell.Picked)));
        panel.SetBinding("DataContext", multi);
        var parent = new StackPanel { DataContext = shell };
        parent.Children.Add(panel);
        var window = new Window { Width = 200, Height = 100, Content = parent };
        Settle(window);
        var shown = panel.DataContext;
        var second = new Item { Name = "second" };

        shell.Picked = second;
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.SameAs(first));
            Assert.That(panel.DataContext, Is.SameAs(second));
        });
    }

    // The first value's pick, the second only telling it changed.
    private sealed class PickedOf : IMultiValueConverter
    {
        public object Convert(object[] values, System.Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            values is [Shell shell, ..] ? shell.Picked : null;

        public object[] ConvertBack(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            throw new System.NotSupportedException();
    }

    [Test]
    public void ABindingOnDataContext_FollowsTheParentsContext()
    {
        var shell = new Shell { Picked = new Item { Name = "first" } };
        var (panel, parent, window) = Bound(shell);
        var other = new Shell { Picked = new Item { Name = "other" } };

        parent.DataContext = other;
        Settle(window);

        Assert.That(panel.DataContext, Is.SameAs(other.Picked));
    }

    private sealed class Span
    {
        public double Low { get; set; }

        public double High { get; set; }
    }

    // The minimum comes first, over the value still shown: cut to it, that value is neither object's.
    [Test]
    public void ABoundedValue_ShownForAnotherObject_IsWrittenToNeither()
    {
        var low = new Span { Low = 24, High = 47 };
        var high = new Span { Low = 48, High = 71 };
        var box = new NumericUpDown { DataContext = low };
        box.SetBinding("Minimum", new Binding(nameof(Span.Low)));
        box.SetBinding("Value", new Binding(nameof(Span.High)) { Mode = BindingMode.TwoWay });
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

    private sealed class SpanOwner : INotifyPropertyChanged
    {
        private Span _shown;

        public Span Shown
        {
            get => _shown;
            set
            {
                _shown = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Shown)));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    // The same with the object on the path to the value, not the context itself.
    [Test]
    public void ABoundedValue_WhoseOwnerIsReplacedOnThePath_IsWrittenToNeither()
    {
        var low = new Span { Low = 24, High = 47 };
        var high = new Span { Low = 48, High = 71 };
        var owner = new SpanOwner { Shown = low };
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

    private sealed class Choice(params Item[] items)
    {
        public Item[] Items { get; } = items;

        public Item Picked { get; set; } = items[0];
    }

    [Test]
    public void AListGivenAnotherObjectsItems_LeavesTheFirstOnesPick()
    {
        var first = new Choice(new Item { Name = "a" }, new Item { Name = "b" });
        var second = new Choice(new Item { Name = "c" }, new Item { Name = "d" });
        var list = new ListBox { DataContext = first };
        list.SetBinding("ItemsSource", new Binding(nameof(Choice.Items)));
        list.SetBinding("SelectedItem", new Binding(nameof(Choice.Picked)) { Mode = BindingMode.TwoWay });
        var window = new Window { Width = 200, Height = 100, Content = list };
        Settle(window);

        list.DataContext = second;
        Settle(window);

        Assert.That((first.Picked, second.Picked, list.SelectedItem), Is.EqualTo((first.Items[0], second.Items[0], (object)second.Items[0])));
    }
}
