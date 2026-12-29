using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Input;
using NUnit.Framework;

namespace Adamantium.UITests;

// F2 binding-storm batching: a runtime source change is coalesced and applied to the target once per frame (flush),
// not synchronously. IsImmediate opts back into synchronous application.
public class BindingBatchingTests
{
    private sealed class Vm : INotifyPropertyChanged
    {
        private string _name;
        public string Name
        {
            get => _name;
            set { _name = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name))); }
        }
        public event PropertyChangedEventHandler PropertyChanged;
    }

    private sealed class CountingConverter : IValueConverter
    {
        public int Count;
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) { Count++; return value; }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value;
    }

    [Test]
    public void RuntimeSourceChange_IsBatched_AppliedOnFlush()
    {
        var vm = new Vm { Name = "A" };
        var target = new TextBlock { DataContext = vm };
        target.SetBinding("Text", new Binding("Name"));

        Assert.That(target.Text, Is.EqualTo("A"), "initial connect push is synchronous");

        vm.Name = "B";
        Assert.That(target.Text, Is.EqualTo("A"), "a runtime source change must be batched, not applied synchronously");

        TreeLoop.Flush(target);
        Assert.That(target.Text, Is.EqualTo("B"), "the per-frame flush applies the batched update");
    }

    [Test]
    public void ManySourceChanges_CoalesceToOneApply()
    {
        var vm = new Vm { Name = "0" };
        var converter = new CountingConverter();
        var target = new TextBlock { DataContext = vm };
        target.SetBinding("Text", new Binding("Name") { Converter = converter });

        var convertsAfterConnect = converter.Count;   // initial connect already converted once

        for (var i = 1; i <= 5; i++) vm.Name = i.ToString();   // 5 rapid changes, all coalesced

        TreeLoop.Flush(target);

        Assert.Multiple(() =>
        {
            Assert.That(converter.Count - convertsAfterConnect, Is.EqualTo(1), "5 source changes should collapse to ONE apply");
            Assert.That(target.Text, Is.EqualTo("5"), "the coalesced apply uses the final source value");
        });
    }

    // The source moved on and the target has not been told yet: what the target changes meanwhile - a list dropping a
    // choice it no longer holds, say - was decided against the old value, and is not written over the new one.
    [Test]
    public void ATargetChangeWhileTheSourceIsAhead_IsNotWrittenOverIt()
    {
        var vm = new Vm { Name = "A" };
        var target = new TextBlock { DataContext = vm };
        target.SetBinding("Text", new Binding("Name") { Mode = BindingMode.TwoWay });

        vm.Name = "B";
        target.SetCurrentValue(TextBlock.TextProperty, "stale");
        var sourceName = vm.Name;
        TreeLoop.Flush(target);

        Assert.Multiple(() =>
        {
            Assert.That(sourceName, Is.EqualTo("B"));
            Assert.That(target.Text, Is.EqualTo("B"));
        });
    }

    // A source that only says it changed - raising its property again with the same value, or every property - is not
    // ahead: what the target changes meanwhile is written back as ever.
    [Test]
    public void ATargetChangeWhileTheSourceRepeatsItself_IsWrittenBack()
    {
        var vm = new Vm { Name = "A" };
        var target = new TextBlock { DataContext = vm };
        target.SetBinding("Text", new Binding("Name") { Mode = BindingMode.TwoWay });

        vm.Name = "A";
        target.SetCurrentValue(TextBlock.TextProperty, "C");

        Assert.That(vm.Name, Is.EqualTo("C"));
    }

    // Once the target has the source's value, what it changes is written back as ever.
    [Test]
    public void ATargetChangeAfterTheFlush_IsWrittenBack()
    {
        var vm = new Vm { Name = "A" };
        var target = new TextBlock { DataContext = vm };
        target.SetBinding("Text", new Binding("Name") { Mode = BindingMode.TwoWay });

        vm.Name = "B";
        TreeLoop.Flush(target);
        target.SetCurrentValue(TextBlock.TextProperty, "C");

        Assert.That(vm.Name, Is.EqualTo("C"));
    }

    [Test]
    public void ImmediateBinding_AppliesSynchronously()
    {
        var vm = new Vm { Name = "A" };
        var target = new TextBlock { DataContext = vm };
        target.SetBinding("Text", new Binding("Name") { IsImmediate = true });

        vm.Name = "B";
        Assert.That(target.Text, Is.EqualTo("B"), "an IsImmediate binding applies synchronously, without a flush");
    }

    [Test]
    public void FlushBudget_CapsAppliesPerFlush_DrainsOverFlushes()
    {
        const int n = 50;
        var converter = new CountingConverter();
        var context = IUIContext.Create(new UIDispatcher(), null, null, new DragSession());   // one instance's loop: the budget is its flush's
        var targets = new List<TextBlock>();
        var vms = new List<Vm>();
        for (var i = 0; i < n; i++)
        {
            var vm = new Vm { Name = "init" };
            var t = new TextBlock { DataContext = vm, UIContext = context };
            t.SetBinding("Text", new Binding("Name") { Converter = converter });
            vms.Add(vm);
            targets.Add(t);
        }

        foreach (var vm in vms) vm.Name = "changed";   // n batched, coalesced dirty bindings

        var queue = context.Bindings;
        queue.MaxAppliesPerFlush = 10;
        var convertsBefore = converter.Count;
        queue.Flush();

        Assert.Multiple(() =>
        {
            Assert.That(converter.Count - convertsBefore, Is.EqualTo(10), "a flush applies at most the budget");
            Assert.That(targets.Count(t => t.Text == "changed"), Is.EqualTo(10), "only the budgeted bindings updated this flush");
        });

        for (var f = 0; f < 10 && targets.Any(t => t.Text != "changed"); f++) queue.Flush();
        Assert.That(targets.All(t => t.Text == "changed"), Is.True, "the over-budget remainder drains over subsequent flushes");
    }

    private sealed class SpanVm : INotifyPropertyChanged
    {
        private double _max = 100;
        private double _end = 100;

        public double Max
        {
            get => _max;
            set { if (_max == value) return; _max = value; Raise(nameof(Max)); }
        }

        public double End
        {
            get => _end;
            set { if (_end == value) return; _end = value; Raise(nameof(End)); }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    // A dependent chain (one control clamps and writes back what another reads) settles within one flush, before layout.
    [Test]
    public void ADependentChain_SettlesWithinOneFlush()
    {
        var vm = new SpanVm();

        // The first slider follows the ceiling, clamps its end against it, and publishes the clamped end.
        var context = IUIContext.Create(new UIDispatcher(), null, null, new DragSession());   // both of one instance: one flush is theirs
        var first = new RangeSlider { DataContext = vm, Minimum = 0, UIContext = context };
        first.SetBinding("Maximum", new Binding("Max"));
        first.SetBinding("UpperValue", new Binding("End") { Mode = BindingMode.TwoWay });

        // The second only reads that end. Its OWN ceiling is fixed, so nothing local can move its value: the new end can
        // reach it only through the view-model - which is exactly the second link of the chain.
        var second = new RangeSlider { DataContext = vm, Minimum = 0, Maximum = 100, UIContext = context };
        second.SetBinding("UpperValue", new Binding("End"));
        context.Bindings.Flush();
        Assert.That(second.UpperValue, Is.EqualTo(100), "both start at the view-model's end");

        // One flush, two links: the ceiling reaches the first slider, whose clamp writes the end back, which must reach
        // the second before layout runs on it.
        vm.Max = 40;
        context.Bindings.Flush();

        Assert.That(first.UpperValue, Is.EqualTo(40), "the first slider clamped its end to the new ceiling");
        Assert.That(second.UpperValue, Is.EqualTo(40),
            "and the second must not be laid out a frame behind the value that clamp published");
    }

    // A pass run while a frame is recorded - an adorner's - leaves the waiting bindings for the next frame's pass: what
    // they move then would be marked after its window recorded, and lost when the frame's marks are cleared.
    [Test]
    public void APassWhileRecording_LeavesTheWaitingBindings_ToTheNextPass()
    {
        var vm = new Vm { Name = "A" };
        var context = IUIContext.Create(new UIDispatcher(), null, null, new DragSession());   // the target and the adorner of one instance
        var target = new TextBlock { DataContext = vm, UIContext = context };
        target.SetBinding("Text", new Binding("Name"));
        var adorner = new TextBlock { UIContext = context };

        vm.Name = "B";
        LayoutManager.GetOrCreate(adorner).ExecuteLayoutPassWhileRecording();
        var whileRecording = target.Text;
        LayoutManager.GetOrCreate(adorner).ExecuteLayoutPass();

        Assert.Multiple(() =>
        {
            Assert.That(whileRecording, Is.EqualTo("A"), "left waiting while the frame is recorded");
            Assert.That(target.Text, Is.EqualTo("B"), "applied by the next frame's pass");
        });
    }

    // Nor does it say the layout settled: a theme change that ended on it hid its busy overlay while the frame was
    // recorded, and the overlay stayed on screen.
    [Test]
    public void APassWhileRecording_DoesNotSayTheLayoutSettled()
    {
        var context = IUIContext.Create(new UIDispatcher(), null, null, new DragSession());
        var layout = LayoutManager.GetOrCreate(new TextBlock { UIContext = context });
        layout.ExecuteLayoutPass();
        var told = 0;
        context.LayoutSettled += _ => told++;

        layout.ExecuteLayoutPassWhileRecording();
        var whileRecording = told;
        layout.ExecuteLayoutPass();

        Assert.That((whileRecording, told), Is.EqualTo((0, 1)));
    }
}
