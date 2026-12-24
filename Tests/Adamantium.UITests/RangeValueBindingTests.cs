using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core.Data;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A binding of a value that names no mode: written back where a user moves the value, read only where the
/// value is only shown.</summary>
[TestFixture]
public class RangeValueBindingTests
{
    private static RangeBase Make(string kind) => kind switch
    {
        "Slider" => new Slider { Maximum = 100 },
        "ScrollBar" => new ScrollBar { Maximum = 100 },
        "RingProgressBar" => new RingProgressBar { Maximum = 100 },
        _ => new ProgressBar { Maximum = 100 }
    };

    [TestCase("Slider", 40)]
    [TestCase("ScrollBar", 40)]
    [TestCase("ProgressBar", 5)]
    [TestCase("RingProgressBar", 5)]
    public void AMovedValue_ReachesTheSource_WhereAUserMovesIt(string kind, double expected)
    {
        var source = new Holder { Level = 5 };
        var range = Make(kind);
        range.DataContext = source;
        range.SetBinding(RangeBase.ValueProperty, new Binding(nameof(Holder.Level)));
        var read = range.Value;

        range.SetCurrentValue(RangeBase.ValueProperty, 40.0);

        Assert.Multiple(() =>
        {
            Assert.That(read, Is.EqualTo(5));
            Assert.That(source.Level, Is.EqualTo(expected));
        });
    }

    [Test]
    public void ASourceThatCannotBeWritten_LeavesTheSliderWorking()
    {
        var slider = new Slider { Maximum = 100, DataContext = new Fixed(5) };
        slider.SetBinding(RangeBase.ValueProperty, new Binding(nameof(Fixed.Level)));

        slider.SetCurrentValue(RangeBase.ValueProperty, 40.0);

        Assert.That(slider.Value, Is.EqualTo(40));
    }

    private sealed class Holder
    {
        public double Level { get; set; }
    }

    private sealed class Fixed(double level)
    {
        public double Level { get; } = level;
    }
}
