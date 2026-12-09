using System.Collections.Generic;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Media.Animation;

/// <summary>Runs a test's tree as its loop's next frame would, short of layout: the work posted to the loop, then the
/// bindings waiting. A tree built in no instance is given one first - the test's application's, as joining one of its
/// windows would, or the tests' own.</summary>
internal static class TreeLoop
{
    private static IDispatcher _tests;

    /// <summary>The instance a test's trees are in: its application's, or - for tests with none - the one instance the
    /// tests share, as every test shared the one process-wide loop before instances had their own.</summary>
    public static IDispatcher Shared => UIAppContext.Current?.Dispatcher ?? (_tests ??= new LoopDispatcher());

    /// <summary>The animations of <see cref="Shared"/>: what a test ticks.</summary>
    public static AnimationManager Animations => Shared.Loop.Animations;

    /// <summary>The compositor of <see cref="Shared"/>.</summary>
    public static Compositor Compositor => Shared.Loop.Compositor;

    /// <summary>The discard queue of <see cref="Shared"/>: what a test drains in place of a frame.</summary>
    public static DiscardQueue Discards => Shared.Loop.Discards;

    /// <summary>The parked views of <see cref="Shared"/>.</summary>
    public static Adamantium.UI.Core.Controls.ParkedVisuals Parked => Shared.Loop.Parked;

    /// <summary>Gives <paramref name="dispatcher"/> to every element under <paramref name="root"/>, itself included, that is
    /// in no instance: what a window gives the tree of its content - here for visual children only, which inherit none.
    /// </summary>
    public static void GiveInstance(IUIComponent root, IDispatcher dispatcher)
    {
        var pending = new Stack<IUIComponent>();
        pending.Push(root);
        while (pending.TryPop(out var element))
        {
            if (element is FundamentalUIComponent { Dispatcher: null } fundamental) fundamental.Dispatcher = dispatcher;
            foreach (var child in element.VisualChildren)
            {
                pending.Push(child);
            }
        }
    }

    /// <summary>An element in <see cref="Shared"/>: what owns a ticker, or names the instance a command ask is for, where a
    /// test has no element of its own to give.</summary>
    public static IFundamentalUIComponent Owner() => new UIComponent { Dispatcher = Shared };

    /// <summary>Applies the bindings waiting in the tree of <paramref name="element"/>.</summary>
    public static void Flush(IFundamentalUIComponent element)
    {
        var loop = Of(element);
        loop.Drain();
        loop.Bindings.Flush();
    }

    /// <summary>The render marks of the tree of <paramref name="element"/> - its instance's, given one first as for
    /// <see cref="Flush"/>: what a frame of that instance clears once it has recorded.</summary>
    public static RenderMarks MarksOf(IFundamentalUIComponent element) => Of(element).RenderMarks;

    /// <summary>The loop of the tree of <paramref name="element"/>; one made for its root if the tree is in no instance.
    /// </summary>
    public static DispatcherLoop Of(IFundamentalUIComponent element)
    {
        if (element.Dispatcher is { } dispatcher)
        {
            return dispatcher.Loop;
        }

        // The top of what the element inherits from: a dispatcher given there reaches it.
        var root = element;
        while (root.InheritanceParent is IFundamentalUIComponent parent)
        {
            root = parent;
        }

        // The test's application's instance, as a window of it would give; the tests' own where there is none.
        var given = Shared;
        ((FundamentalUIComponent)root).Dispatcher = given;
        return given.Loop;
    }

    /// <summary>Makes the calling thread the loop thread of <see cref="Shared"/> until disposed, as the loop's own thread
    /// is: what a test builds there that is no element - a brush, a drawing of a dictionary - is of that instance.
    /// </summary>
    public static System.IDisposable AsLoopThread()
    {
        var before = System.Threading.SynchronizationContext.Current;
        System.Threading.SynchronizationContext.SetSynchronizationContext(new LoopSynchronizationContext(Shared.Loop));
        return new Restore(before);
    }

    private sealed class Restore(System.Threading.SynchronizationContext before) : System.IDisposable
    {
        public void Dispose() => System.Threading.SynchronizationContext.SetSynchronizationContext(before);
    }
}
