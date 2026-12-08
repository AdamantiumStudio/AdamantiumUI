using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Media.Animation;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>Two UI instances at once, each on a thread of its own, as a window and a scene's plates will be: their frames
/// run side by side - work posted to the loop, bindings, animations, layout, discards - and neither reaches into the
/// other's.</summary>
[TestFixture]
public class TwoInstancesTests
{
    private const int Rows = 300;
    private const int Animated = 100;
    private const int Frames = 240;
    private const int RemoveEvery = 30;

    private sealed class Row : INotifyPropertyChanged
    {
        private string _name;
        private double _width;

        public event PropertyChangedEventHandler PropertyChanged;

        public string Name
        {
            get => _name;
            set
            {
                _name = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        }

        public double Width
        {
            get => _width;
            set
            {
                _width = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Width)));
            }
        }
    }

    // One instance: its dispatcher, its tree, and what its frames did, on its own thread.
    private sealed class Instance(string tag)
    {
        private readonly List<Row> _data = new();
        private readonly List<TextBlock> _texts = new();
        private readonly List<Border> _bars = new();
        private StackPanel _stack;

        public string Tag { get; } = tag;
        public LoopDispatcher Dispatcher { get; private set; }
        public Rendering.TestRoot Root { get; private set; }
        public Exception Failure { get; private set; }
        public int Removed { get; private set; }
        public int PostedRan { get; private set; }
        public IReadOnlyList<Row> Data => _data;
        public IReadOnlyList<TextBlock> Texts => _texts;
        public IReadOnlyList<Border> Bars => _bars;

        public void Run(Barrier start)
        {
            try
            {
                Dispatcher = new LoopDispatcher();
                Dispatcher.Loop.Claim();
                Root = new Rendering.TestRoot(800, 600) { Dispatcher = Dispatcher };
                Build();
                start.SignalAndWait();
                for (var frame = 0; frame < Frames; frame++)
                {
                    Frame(frame);
                }
            }
            catch (Exception failure)
            {
                Failure = failure;
                start.RemoveParticipant();
            }
        }

        private void Build()
        {
            _stack = new StackPanel();
            for (var i = 0; i < Rows; i++)
            {
                var row = new Row { Name = $"{Tag} {i}", Width = 10 + i % 40 };
                _data.Add(row);
                var text = new TextBlock();
                text.SetBinding(TextBlock.TextProperty, new Binding(nameof(Row.Name)));
                _texts.Add(text);
                var bar = new Border { Height = 4 };
                bar.SetBinding(MeasurableUIComponent.WidthProperty, new Binding(nameof(Row.Width)));
                _bars.Add(bar);
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                line.Children.Add(text);
                line.Children.Add(bar);
                _stack.Children.Add(new Border { DataContext = row, Child = line });
            }

            Root.Add(_stack);
            for (var i = 0; i < Animated; i++)
            {
                _bars[i].BeginAnimation(MeasurableUIComponent.HeightProperty,
                    new DoubleAnimation { From = 2, To = 6, Duration = TimeSpan.FromSeconds(1), IterationCount = double.PositiveInfinity });
            }
        }

        private void Frame(int frame)
        {
            for (var i = 0; i < _data.Count; i++)
            {
                _data[i].Name = $"{Tag} {i} @{frame}";
                _data[i].Width = 10 + (i + frame) % 40;
            }

            // Work posted from a worker, as a store loading in the background answers.
            Task.Run(() => Root.PostToLoop(() => PostedRan++)).Wait();

            var loop = Dispatcher.Loop;
            loop.Drain();
            loop.Animations.Tick(1.0 / 60);
            LayoutManager.GetOrCreate(Root).ExecuteLayoutPass();

            if (frame % RemoveEvery == RemoveEvery - 1)
            {
                var last = _stack.Children.Count - 1;
                var gone = (Border)_stack.Children[last];
                _stack.Children.RemoveAt(last);
                _data.RemoveAt(last);
                _texts.RemoveAt(last);
                _bars.RemoveAt(last);
                DiscardedVisuals.PublishSubtree(gone);
                loop.Discards.DrainAll();
                Removed++;
            }
        }
    }

    [Test]
    public void TwoInstancesOnTwoThreads_RunTheirFramesSideBySide_WithoutReachingIntoEachOther()
    {
        var first = new Instance("first");
        var second = new Instance("second");
        using var start = new Barrier(2);
        var threads = new[] { new Thread(() => first.Run(start)), new Thread(() => second.Run(start)) };
        foreach (var thread in threads) thread.Start();
        foreach (var thread in threads) Assert.That(thread.Join(TimeSpan.FromMinutes(2)), Is.True, "a frame hung");

        Assert.Multiple(() =>
        {
            Assert.That(first.Failure, Is.Null, first.Failure?.ToString());
            Assert.That(second.Failure, Is.Null, second.Failure?.ToString());
        });

        foreach (var instance in new[] { first, second })
        {
            var loop = instance.Dispatcher.Loop;
            var other = ReferenceEquals(instance, first) ? second : first;
            Assert.Multiple(() =>
            {
                for (var i = 0; i < instance.Texts.Count; i++)
                {
                    Assert.That(instance.Texts[i].Text, Is.EqualTo(instance.Data[i].Name), $"{instance.Tag}: row {i}'s binding");
                }

                Assert.That(instance.PostedRan, Is.EqualTo(Frames), $"{instance.Tag}: what was posted ran on its own loop");
                Assert.That(loop.Animations.Ticks, Is.EqualTo(Frames), $"{instance.Tag}: its animations ticked by its frames only");
                Assert.That(loop.Animations.ActiveCount, Is.EqualTo(Animated), $"{instance.Tag}: its animations, not the other's");
                Assert.That(loop.Discards.ReleasedBatches, Is.EqualTo(instance.Removed),
                    $"{instance.Tag}: it released its own discards, one batch each");
                Assert.That(loop.LayoutManagers.TryGetValue(instance.Root, out _), Is.True, $"{instance.Tag}: lays out its root");
                Assert.That(loop.LayoutManagers.TryGetValue(other.Root, out _), Is.False, $"{instance.Tag}: not the other's root");
                foreach (var bar in instance.Bars)
                {
                    Assert.That(bar.Height, Is.InRange(2.0, 6.0), $"{instance.Tag}: an animated or still bar");
                }

                Assert.That(EveryElementIsOf(instance.Root, instance.Dispatcher), Is.True,
                    $"{instance.Tag}: every element of its tree is of its instance");
            });
        }
    }

    private static bool EveryElementIsOf(IUIComponent root, IDispatcher dispatcher)
    {
        var pending = new Stack<IUIComponent>();
        pending.Push(root);
        while (pending.TryPop(out var element))
        {
            if (!ReferenceEquals(element.Dispatcher, dispatcher)) return false;
            foreach (var child in element.VisualChildren) pending.Push(child);
        }

        return true;
    }
}
