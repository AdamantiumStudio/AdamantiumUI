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
using Adamantium.UI.Input;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>What the whole process tells - the language, the OS appearance - each instance takes on its own loop, for its
/// own trees; a theme changes on its instance's loop whoever asks; a theme swap sweeps its own instance's elements from
/// the brushes; the named brushes every instance shares are frozen.</summary>
[TestFixture]
public class InstanceFollowsTests
{
    [Test]
    public void ALanguageChange_ReachesEachInstance_OnItsOwnLoop()
    {
        var language = Languages.Current;
        try
        {
            Languages.Current = "en";
            var first = new LanguageInstanceOnItsThread();
            var second = new LanguageInstanceOnItsThread();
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
        var firstInstance = IUIContext.Create(new UIDispatcher(), null, null, new DragSession());
        var first = new Border { UIContext = firstInstance, Background = shared };
        var second = new Border { UIContext = IUIContext.Create(new UIDispatcher(), null, null, new DragSession()), Background = shared };
        var owned = (shared.IsOwnedBy(first), shared.IsOwnedBy(second));

        Brush.SweepEveryBrush(firstInstance);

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

        Assert.Multiple(() =>
        {
            Assert.That(() => Brushes.Red.Color = Colors.Blue, Throws.InvalidOperationException, "a frozen brush refuses it");
            Assert.That(Brushes.Red.IsFrozen, Is.True);
            Assert.That(Brushes.Red.Color, Is.EqualTo(Colors.Red), "no instance repaints what every instance shows");
            Assert.That(Brushes.Red.IsOwnedBy(border), Is.False, "nothing to tell its owners, so none are recorded");
        });
    }

    [Test]
    public void AnElementFollowingTheOs_IsHeldByItsOwnInstance_FromTheMomentItJoins()
    {
        var firstRoot = new Rendering.TestRoot { UIContext = IUIContext.Create(new UIDispatcher(), null, null, new DragSession()) };
        var secondRoot = new Rendering.TestRoot { UIContext = IUIContext.Create(new UIDispatcher(), null, null, new DragSession()) };
        var inFirst = new Border();
        firstRoot.Add(inFirst);
        ThemeContext.SetVariant(inFirst, ThemeVariant.System);
        var joinsLater = new Border();
        ThemeContext.SetVariant(joinsLater, ThemeVariant.System);
        secondRoot.Add(joinsLater);

        Assert.Multiple(() =>
        {
            Assert.That(Holds(firstRoot.UIContext, inFirst), Is.True, "held by its instance");
            Assert.That(Holds(secondRoot.UIContext, inFirst), Is.False, "not by the other");
            Assert.That(Holds(secondRoot.UIContext, joinsLater), Is.True, "one that asked before joining, once joined");
        });
    }

    [Test]
    public void ATheme_ChangesOnItsInstancesLoop_WhoeverAsks()
    {
        var context = IUIContext.Create(new UIDispatcher(), null, null, new DragSession());
        var resources = new ResourceManager { Dispatcher = context.Dispatcher };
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
            context.Dispatcher.Claim();
            claimed.Set();
            asked.Wait(TimeSpan.FromSeconds(30));
            context.Dispatcher.Drain();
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

    [Test]
    public void ABindingOfNoElement_FollowsTheLanguage_InTheInstanceWhoseLoopMadeIt()
    {
        var language = Languages.Current;
        try
        {
            Languages.Current = "en";
            CaptionOfNoElement caption;
            using (TreeLoop.AsLoopThread())
            {
                caption = new CaptionOfNoElement();
                caption.SetBinding(CaptionOfNoElement.TextProperty,
                    new Binding("Value") { Source = new FormattedReading(), StringFormat = "{0:N1}" });
                Languages.Current = "ru";
                TreeLoop.Shared.Drain();
                TreeLoop.Context.Bindings.Flush();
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
            var firstRoot = new Rendering.TestRoot { UIContext = IUIContext.Create(new UIDispatcher(), null, null, new DragSession()) };
            var secondRoot = new Rendering.TestRoot { UIContext = IUIContext.Create(new UIDispatcher(), null, null, new DragSession()) };
            var text = new TextBlock();
            firstRoot.Add(text);
            var binding = text.SetBinding(TextBlock.TextProperty,
                new Binding("Value") { Source = new FormattedReading(), StringFormat = "{0:N1}" });
            firstRoot.Remove(text);
            text.UIContext = secondRoot.UIContext;
            secondRoot.Add(text);

            Languages.Current = "ru";
            firstRoot.Dispatcher.Drain();
            secondRoot.Dispatcher.Drain();
            secondRoot.UIContext.Bindings.Flush();

            Assert.Multiple(() =>
            {
                Assert.That(binding.Language?.In, Is.SameAs(secondRoot.UIContext), "followed where it is now");
                Assert.That(text.Text, Is.Not.EqualTo("1,234.5"), "and written in the new language there");
            });
        }
        finally
        {
            Languages.Current = language;
        }
    }

    [Test]
    public void AnElementFollowingTheOs_IsHeldOnce_HoweverOftenItComesBack()
    {
        var root = new Rendering.TestRoot { UIContext = IUIContext.Create(new UIDispatcher(), null, null, new DragSession()) };
        var holder = new Border();
        root.Add(holder);
        var border = new Border();
        ThemeContext.SetVariant(border, ThemeVariant.System);
        for (var visit = 0; visit < 5; visit++)
        {
            holder.Child = border;
            holder.Child = null;
        }

        lock (root.UIContext.SystemFollowers)
        {
            Assert.That(root.UIContext.SystemFollowers, Has.Count.EqualTo(1));
        }
    }

    private static bool Holds(IUIContext context, FundamentalUIComponent element)
    {
        lock (context.SystemFollowers)
        {
            foreach (var follower in context.SystemFollowers)
            {
                if (follower.TryGetTarget(out var held) && ReferenceEquals(held, element))
                    return true;
            }
        }

        return false;
    }
}
