using Adamantium.UI.Core;
using System;
using System.Globalization;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.UITests;

// A converted value is kept with the source object, so one item rebound keeps its converted brush. What it is kept
// under decides how much is kept.
[TestFixture]
public class ConvertCacheTests
{
    private sealed class Swatch
    {
        public string Color { get; set; } = "Red";
    }

    private sealed class ToBrush : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            new SolidColorBrush(parameter is "Blue" ? Colors.Blue : Colors.Red);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    // Counts what it converted.
    private sealed class CountingToBrush : IValueConverter
    {
        public int Converted;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            Converted++;
            return new SolidColorBrush(Colors.Red);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    private static Border Bound(Swatch swatch, IValueConverter converter, object parameter = null)
    {
        var border = new Border { DataContext = swatch };
        border.SetBinding("Background", new Binding("Color") { Converter = converter, ConverterParameter = parameter });
        TreeLoop.Flush(border);
        return border;
    }

    // A converter made per element was a key of its own each time, so every element ever realized
    // for an item left its brush with the item - thousands a visit to a page of swatches.
    [Test]
    public void AConverterMadePerElement_DoesNotPileUpConvertedValues()
    {
        var swatch = new Swatch();
        var first = FirstBrush(swatch);

        Bound(swatch, new ToBrush());
        for (var i = 0; i < 3 && first.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.That(first.IsAlive, Is.False);
        GC.KeepAlive(swatch);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference FirstBrush(Swatch swatch)
    {
        var first = Bound(swatch, new ToBrush());
        var brush = new WeakReference(first.Background);
        Adamantium.UI.Core.DiscardedVisuals.Publish(first);
        TreeLoop.Discards.Drain(int.MaxValue);
        first.UIContext?.RenderMarks.Clear();
        return brush;
    }

    // Bound before it joins an instance - a template's view gets its data before it is hosted - on a loop's thread: kept
    // by that loop, so the item is converted once for every view realized for it.
    [Test]
    public void ViewsBoundBeforeTheyJoin_OnALoopsThread_ConvertTheItemOnce()
    {
        var swatch = new Swatch();
        var converter = new CountingToBrush();
        Brush shown = null;
        var thread = new System.Threading.Thread(() =>
        {
            // As the loop's thread of a UI context runs: claimed, with the loop's synchronization context.
            var context = new UIContext(new Adamantium.UI.Core.Dispatcher.LoopDispatcher(), null, null);
            context.Dispatcher.Loop.Claim();
            System.Threading.SynchronizationContext.SetSynchronizationContext(
                new Adamantium.UI.Core.LoopSynchronizationContext(context.Dispatcher.Loop));
            Unhosted(swatch, converter);
            shown = Unhosted(swatch, converter).Background;
        }) { IsBackground = true };
        thread.Start();
        Assert.That(thread.Join(TimeSpan.FromSeconds(10)), Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.Not.Null, "shown");
            Assert.That(converter.Converted, Is.EqualTo(1), "converted once");
        });
    }

    private static Border Unhosted(Swatch swatch, IValueConverter converter)
    {
        var border = new Border { DataContext = swatch };
        border.SetBinding("Background", new Binding("Color") { Converter = converter });
        return border;
    }

    // The parameter was not part of what the value was kept under: two bindings of one property through one converter,
    // told apart only by their parameters, were both handed the first one's answer.
    [Test]
    public void TheSameConverterWithAnotherParameter_ConvertsAnew()
    {
        var swatch = new Swatch();
        var converter = new ToBrush();

        var red = Bound(swatch, converter, "Red");
        var blue = Bound(swatch, converter, "Blue");

        Assert.Multiple(() =>
        {
            Assert.That(((SolidColorBrush)red.Background).Color, Is.EqualTo(Colors.Red));
            Assert.That(((SolidColorBrush)blue.Background).Color, Is.EqualTo(Colors.Blue));
        });
    }
}
