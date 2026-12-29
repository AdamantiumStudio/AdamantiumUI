using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.UITests;

// A theme brush lists every element painting with it, so a recolor reaches them all. A discarded element has to leave
// that list - an element that was never in a tree has no leaving of the tree to do it for it, and the brush, which
// lives as long as the theme, held it and whatever it hangs on.
[TestFixture]
public class BrushOwnerReleaseTests
{
    [Test]
    public void ADiscardedElement_IsNoLongerOwnedByItsBrush()
    {
        var shared = new SolidColorBrush(Colors.Red);
        var element = new Border { Background = shared };
        Assume.That(shared.IsOwnedBy(element), "painting with the brush makes the element its owner");

        DiscardedVisuals.Publish(element);
        TreeLoop.Discards.Drain(int.MaxValue);

        Assert.That(shared.IsOwnedBy(element), Is.False);
    }

    // A part a control builds anew while its view is not shown yet - built off the loop thread - leaves no tree, and nobody
    // discards it: a theme brush held the calendar's first months, and with them the whole page, at every visit.
    [Test]
    public void APartDroppedFromATreeNotShownYet_IsNoLongerOwnedByItsBrush()
    {
        var shared = new SolidColorBrush(Colors.Red);
        var nested = new Border { Background = shared };
        var part = new Border { Background = shared, Child = nested };
        var holder = new StackPanel();
        holder.Children.Add(part);
        Assume.That(shared.IsOwnedBy(part) && shared.IsOwnedBy(nested));

        holder.Children.Clear();

        Assert.Multiple(() =>
        {
            Assert.That(shared.IsOwnedBy(part), Is.False, "the part");
            Assert.That(shared.IsOwnedBy(nested), Is.False, "what it holds");
        });
    }

    [Test]
    public void APartDroppedAndShownAfterAll_PaintsWithItsBrushAgain()
    {
        var shared = new SolidColorBrush(Colors.Red);
        var part = new Border { Background = shared };
        var holder = new StackPanel();
        holder.Children.Add(part);
        holder.Children.Clear();

        var window = new Window { Width = 200, Height = 100, Content = part };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);

        Assert.That(shared.IsOwnedBy(part), Is.True);
    }

    [Test]
    public void WhatIsAddedToAPartDropped_IsNotOwnedByItsBrush()
    {
        var shared = new SolidColorBrush(Colors.Red);
        var part = new Border();
        var holder = new StackPanel();
        holder.Children.Add(part);
        holder.Children.Clear();
        var late = new Border { Background = shared };

        part.Child = late;

        Assert.That(shared.IsOwnedBy(late), Is.False);
    }

    // A sweep the brush makes as it takes the part back drops it again: in no tree, it counts as gone.
    [Test]
    public void APartPutBackAsItsBrushSweeps_PaintsWithItOnceShown()
    {
        var shared = new SolidColorBrush(Colors.Red);
        var part = new Border { Background = shared };
        var holder = new StackPanel();
        holder.Children.Add(part);
        holder.Children.Clear();
        for (var i = 0; i < 40; i++)
        {
            _ = new Border { Background = shared };
            holder.Children.Add(part);
            holder.Children.Clear();
        }

        holder.Children.Add(part);
        var window = new Window { Width = 200, Height = 100, Content = holder };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);

        Assert.That(shared.IsOwnedBy(part), Is.True);
    }

    // ...however it took the brush. Leaving gave up what the element's properties held at that moment, so a brush taken
    // by any other way held on to the element - a theme brush held a thrown-away slider's thumb, and with it the page.
    [Test]
    public void ABrushTakenOtherThanByAProperty_LetsGoOfTheElementOnDiscard()
    {
        var shared = new SolidColorBrush(Colors.Red);
        var element = new Border { Background = new SolidColorBrush(Colors.Blue) };
        ((IRenderAttachable)shared).AttachTo(element);
        Assume.That(shared.IsOwnedBy(element), "the element is an owner, though no property of it holds the brush");

        DiscardedVisuals.Publish(element);
        TreeLoop.Discards.Drain(int.MaxValue);

        Assert.That(shared.IsOwnedBy(element), Is.False);
    }

    // A run is not in the visual tree, so nothing that walks it reaches the run, and a run painting with a theme brush
    // would keep its block and the page. Only elements own a brush - a run never does, nested in a span or not.
    [Test]
    public void ARunPaintingWithABrush_NeverOwnsIt()
    {
        var shared = new SolidColorBrush(Colors.Red);
        var run = new Adamantium.UI.Controls.Text.Run { Text = "a", Foreground = shared };
        var nested = new Adamantium.UI.Controls.Text.Run { Text = "b", Foreground = shared };
        var bold = new Adamantium.UI.Controls.Text.Bold();
        bold.Inlines.Add(nested);
        var block = new Adamantium.UI.Controls.Text.TextBlock();
        block.Inlines.Add(run);
        block.Inlines.Add(bold);

        Assert.Multiple(() =>
        {
            Assert.That(shared.IsOwnedBy(run), Is.False, "the run");
            Assert.That(shared.IsOwnedBy(nested), Is.False, "the run inside a span");
        });
    }

    // An element coming back into the tree re-takes what it paints with. An inherited brush that changed while it was out
    // is resolved by that very walk, and the resolution took the link as well: the brush held the element twice, a
    // discard gave up once, and the theme brush held the element for good.
    [Test]
    public void AnInheritedBrushThatChangedWhileTheElementWasOut_LetsGoOfItOnDiscard()
    {
        var shared = new SolidColorBrush(Colors.Red);
        var other = new SolidColorBrush(Colors.Blue);
        var child = new Border();
        var parent = new Border { Foreground = shared, Child = child };
        var window = new Adamantium.UI.Controls.Window { Width = 200, Height = 100, Content = parent };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        Assume.That(child.Foreground, Is.SameAs(shared), "the child paints with what its parent passes down");

        parent.Child = null;
        Assume.That(child.RenderAttachmentsReleased, "leaving the tree gives the links up");
        parent.Foreground = other;
        parent.Child = child;
        Assume.That(child.RenderAttachmentsReleased, Is.False, "coming back takes them again");

        DiscardedVisuals.Publish(child);
        TreeLoop.Discards.Drain(int.MaxValue);

        Assert.Multiple(() =>
        {
            Assert.That(other.IsOwnedBy(child), Is.False, "the brush it paints with now");
            Assert.That(shared.IsOwnedBy(child), Is.False, "the brush it painted with before");
        });
    }
}
