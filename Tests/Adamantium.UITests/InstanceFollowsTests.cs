using System;
using System.Threading;
using Adamantium.Localization;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>What the whole process tells - the language, the OS appearance - each instance takes on its own loop, for its
/// own trees; a theme changes on its instance's loop whoever asks; a theme swap sweeps its own instance's elements from
/// the brushes; the named brushes every instance shares are frozen.</summary>
[TestFixture]
public class InstanceFollowsTests
{
    private sealed class Reading
    {
        public double Value => 1234.5;
    }

    // An instance on a thread of its own: a text written in the language's culture, and the thread it was written on.
    private sealed class LanguageInstance
    {
        private readonly ManualResetEventSlim _ready = new();
        private volatile bool _changed;

        public int Thread { get; private set; }
        public int WrittenOn { get; private set; }
        public string Text { get; private set; }
        public Exception Failure { get; private set; }

        public void Run(ManualResetEventSlim languageChanged)
        {
            try
            {
                Thread = Environment.CurrentManagedThreadId;
                var dispatcher = new LoopDispatcher();
                dispatcher.Loop.Claim();
                var root = new Rendering.TestRoot { Dispatcher = dispatcher };
                var text = new TextBlock();
                root.Add(text);
                text.SetBinding(TextBlock.TextProperty,
                    new Binding("Value") { Source = new Reading(), StringFormat = "{0:N1}" });
                dispatcher.Loop.Drain();
                dispatcher.Loop.Bindings.Flush();
                text.PropertyChanged += (_, e) =>
                {
                    if (e.Property != TextBlock.TextProperty) return;
                    WrittenOn = Environment.CurrentManagedThreadId;
                    _changed = true;
                };
                _ready.Set();

                languageChanged.Wait(TimeSpan.FromSeconds(30));
                for (var turn = 0; turn < 1000 && !_changed; turn++)
                {
                    dispatcher.Loop.Drain();
                    dispatcher.Loop.Bindings.Flush();
                    System.Threading.Thread.Sleep(1);
                }

                Text = text.Text;
            }
            catch (Exception failure)
            {
                Failure = failure;
                _ready.Set();
            }
        }

        public void WaitReady() => _ready.Wait(TimeSpan.FromSeconds(30));
    }

    [Test]
    public void ALanguageChange_ReachesEachInstance_OnItsOwnLoop()
    {
        var language = Languages.Current;
        try
        {
            Languages.Current = "en";
            var first = new LanguageInstance();
            var second = new LanguageInstance();
            using var changed = new ManualResetEventSlim();
            var threads = new[] { new Thread(() => first.Run(changed)), new Thread(() => second.Run(changed)) };
            foreach (var thread in threads) thread.Start();
            first.WaitReady();
            second.WaitReady();

            Languages.Current = "ru";
            changed.Set();
            foreach (var thread in threads) Assert.That(thread.Join(TimeSpan.FromMinutes(1)), Is.True, "an instance hung");

            foreach (var instance in new[] { first, second })
            {
                Assert.Multiple(() =>
                {
                    Assert.That(instance.Failure, Is.Null, instance.Failure?.ToString());
                    Assert.That(instance.Text, Is.Not.EqualTo("1,234.5"), "written in the new language");
                    Assert.That(instance.WrittenOn, Is.EqualTo(instance.Thread), "on the thread of its own loop");
                });
            }
        }
        finally
        {
            Languages.Current = language;
        }
    }

    [Test]
    public void AThemeSwap_SweepsFromASharedBrush_ItsOwnInstancesElementsOnly()
    {
        // Elements of two instances painting with one brush, in no tree: what a sweep is for.
        var shared = new SolidColorBrush(Colors.Teal);
        var firstInstance = new LoopDispatcher();
        var first = new Border { Dispatcher = firstInstance, Background = shared };
        var second = new Border { Dispatcher = new LoopDispatcher(), Background = shared };
        var owned = (shared.IsOwnedBy(first), shared.IsOwnedBy(second));

        Brush.SweepEveryBrush(firstInstance.Loop);

        Assert.Multiple(() =>
        {
            Assert.That(owned, Is.EqualTo((true, true)), "both painted with it");
            Assert.That(shared.IsOwnedBy(first), Is.False, "the swapping instance's gone element is swept");
            Assert.That(shared.IsOwnedBy(second), Is.True, "the other instance's is its own to judge");
        });
    }

    [Test]
    public void ANamedBrush_IsFrozen_AndKeepsNoOwners()
    {
        var root = new Rendering.TestRoot();
        var border = new Border { Background = Brushes.Red };
        root.Add(border);

        Brushes.Red.Color = Colors.Blue;

        Assert.Multiple(() =>
        {
            Assert.That(Brushes.Red.IsFrozen, Is.True);
            Assert.That(Brushes.Red.Color, Is.EqualTo(Colors.Red), "no instance repaints what every instance shows");
            Assert.That(Brushes.Red.IsOwnedBy(border), Is.False, "nothing to tell its owners, so none are kept");
        });
    }

    [Test]
    public void AnElementFollowingTheOs_IsKeptByItsOwnInstance_FromTheMomentItJoins()
    {
        var firstRoot = new Rendering.TestRoot { Dispatcher = new LoopDispatcher() };
        var secondRoot = new Rendering.TestRoot { Dispatcher = new LoopDispatcher() };
        var inFirst = new Border();
        firstRoot.Add(inFirst);
        ThemeContext.SetVariant(inFirst, ThemeVariant.System);
        var joinsLater = new Border();
        ThemeContext.SetVariant(joinsLater, ThemeVariant.System);
        secondRoot.Add(joinsLater);

        Assert.Multiple(() =>
        {
            Assert.That(Holds(firstRoot.Dispatcher.Loop, inFirst), Is.True, "kept by its instance");
            Assert.That(Holds(secondRoot.Dispatcher.Loop, inFirst), Is.False, "not by the other");
            Assert.That(Holds(secondRoot.Dispatcher.Loop, joinsLater), Is.True, "one that asked before joining, once joined");
        });
    }

    [Test]
    public void ATheme_ChangesOnItsInstancesLoop_WhoeverAsks()
    {
        var dispatcher = new LoopDispatcher();
        var resources = new ResourceManager { Loop = dispatcher.Loop };
        var themes = new ThemeManager(resources, () => []);
        var fluent = new Fluent();
        themes.AddTheme(fluent.Name, fluent);
        int? changedOn = null;
        themes.ThemeChanged += (_, _) => changedOn = Environment.CurrentManagedThreadId;
        var loopThread = 0;
        var claimed = new ManualResetEventSlim();
        var asked = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            loopThread = Environment.CurrentManagedThreadId;
            dispatcher.Loop.Claim();
            claimed.Set();
            asked.Wait(TimeSpan.FromSeconds(30));
            dispatcher.Loop.Drain();
        });
        thread.Start();
        claimed.Wait(TimeSpan.FromSeconds(30));

        themes.SetTheme(fluent);
        var beforeTheLoopRan = changedOn;
        asked.Set();
        Assert.That(thread.Join(TimeSpan.FromMinutes(1)), Is.True, "the loop hung");

        Assert.Multiple(() =>
        {
            Assert.That(beforeTheLoopRan, Is.Null, "not on the asking thread");
            Assert.That(changedOn, Is.EqualTo(loopThread), "on the loop of the instance");
            Assert.That(themes.CurrentTheme, Is.SameAs(fluent));
        });
    }

    // A header, a word of a dictionary: written in the language's culture, on no element.
    private sealed class Caption : AdamantiumComponent
    {
        public static readonly AdamantiumProperty TextProperty = AdamantiumProperty.Register(nameof(Text), typeof(string),
            typeof(Caption), new PropertyMetadata(null));

        public string Text => GetValue<string>(TextProperty);
    }

    [Test]
    public void ABindingOfNoElement_FollowsTheLanguage_InTheInstanceWhoseLoopMadeIt()
    {
        var language = Languages.Current;
        try
        {
            Languages.Current = "en";
            Caption caption;
            using (TreeLoop.AsLoopThread())
            {
                caption = new Caption();
                caption.SetBinding(Caption.TextProperty,
                    new Binding("Value") { Source = new Reading(), StringFormat = "{0:N1}" });
                Languages.Current = "ru";
                TreeLoop.Shared.Loop.Drain();
                TreeLoop.Shared.Loop.Bindings.Flush();
            }

            Assert.That(caption.Text, Is.Not.EqualTo("1,234.5"));
        }
        finally
        {
            Languages.Current = language;
        }
    }

    [Test]
    public void ABindingWhoseElementMovedToAnotherInstance_FollowsTheLanguageThere()
    {
        var language = Languages.Current;
        try
        {
            Languages.Current = "en";
            var firstRoot = new Rendering.TestRoot { Dispatcher = new LoopDispatcher() };
            var secondRoot = new Rendering.TestRoot { Dispatcher = new LoopDispatcher() };
            var text = new TextBlock();
            firstRoot.Add(text);
            var binding = text.SetBinding(TextBlock.TextProperty,
                new Binding("Value") { Source = new Reading(), StringFormat = "{0:N1}" });
            firstRoot.Remove(text);
            text.Dispatcher = secondRoot.Dispatcher;
            secondRoot.Add(text);

            Languages.Current = "ru";
            firstRoot.Dispatcher.Loop.Drain();
            secondRoot.Dispatcher.Loop.Drain();
            secondRoot.Dispatcher.Loop.Bindings.Flush();

            Assert.Multiple(() =>
            {
                Assert.That(binding.FollowsLanguageIn, Is.SameAs(secondRoot.Dispatcher.Loop), "followed where it is now");
                Assert.That(text.Text, Is.Not.EqualTo("1,234.5"), "and written in the new language there");
            });
        }
        finally
        {
            Languages.Current = language;
        }
    }

    [Test]
    public void AnElementFollowingTheOs_IsKeptOnce_HoweverOftenItComesBack()
    {
        var root = new Rendering.TestRoot { Dispatcher = new LoopDispatcher() };
        var holder = new Border();
        root.Add(holder);
        var border = new Border();
        ThemeContext.SetVariant(border, ThemeVariant.System);
        for (var visit = 0; visit < 5; visit++)
        {
            holder.Child = border;
            holder.Child = null;
        }

        lock (root.Dispatcher.Loop.SystemFollowers)
        {
            Assert.That(root.Dispatcher.Loop.SystemFollowers, Has.Count.EqualTo(1));
        }
    }

    private static bool Holds(DispatcherLoop loop, FundamentalUIComponent element)
    {
        lock (loop.SystemFollowers)
        {
            foreach (var follower in loop.SystemFollowers)
            {
                if (follower.TryGetTarget(out var held) && ReferenceEquals(held, element)) return true;
            }
        }

        return false;
    }
}
