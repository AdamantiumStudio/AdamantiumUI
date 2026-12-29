using System.Collections.Generic;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Input;

/// <summary>Runs a test's tree as its loop's next frame would, short of layout: the work posted to the loop, then the
/// bindings waiting. A tree built in no context is given one first - the test's application's, as joining one of its
/// windows would, or the tests' own.</summary>
internal static class TreeLoop
{
    private static IUIContext _tests;

    /// <summary>The context a test's trees are in: its application's, or - for tests with none - the one context the
    /// tests share, as every test shared the one process-wide loop before contexts had their own.</summary>
    public static IUIContext Context => UIAppContext.Current?.UIContext ?? (_tests ??= IUIContext.Create(new UIDispatcher(), null, null, new DragSession()));

    /// <summary>The dispatcher of <see cref="Context"/>.</summary>
    public static IDispatcher Shared => Context.Dispatcher;

    /// <summary>The animations of <see cref="Context"/>: what a test ticks.</summary>
    public static AnimationManager Animations => Context.Animations;

    /// <summary>The compositor of <see cref="Context"/>.</summary>
    public static Compositor Compositor => Context.Compositor;

    /// <summary>The discard queue of <see cref="Context"/>: what a test drains in place of a frame.</summary>
    public static DiscardQueue Discards => Context.Discards;

    /// <summary>The parked views of <see cref="Context"/>.</summary>
    public static Adamantium.UI.Core.Controls.ParkedVisuals Parked => Context.Parked;

    /// <summary>Gives <paramref name="context"/> to every element under <paramref name="root"/>, itself included, that is
    /// in no context: what a window gives the tree of its content - here for visual children only, which inherit none.
    /// </summary>
    public static void GiveContext(IUIComponent root, IUIContext context)
    {
        var pending = new Stack<IUIComponent>();
        pending.Push(root);
        while (pending.TryPop(out var element))
        {
            if (element is FundamentalUIComponent { UIContext: null } fundamental) fundamental.UIContext = context;
            foreach (var child in element.VisualChildren)
            {
                pending.Push(child);
            }
        }
    }

    /// <summary>An element in <see cref="Context"/>: what owns a ticker, or names the context a command ask is for, where a
    /// test has no element of its own to give.</summary>
    public static IFundamentalUIComponent Owner() => new UIComponent { UIContext = Context };

    /// <summary>Applies the bindings waiting in the tree of <paramref name="element"/>.</summary>
    public static void Flush(IFundamentalUIComponent element)
    {
        var context = ContextOf(element);
        context.Dispatcher.Drain();
        context.Bindings.Flush();
    }

    /// <summary>The render marks of the tree of <paramref name="element"/> - its context's, given one first as for
    /// <see cref="Flush"/>: what a frame of that context clears once it has recorded.</summary>
    public static RenderMarks MarksOf(IFundamentalUIComponent element) => ContextOf(element).RenderMarks;

    /// <summary>The loop of the tree of <paramref name="element"/>; its root given a context first if the tree is in none.
    /// </summary>
    public static IDispatcher Of(IFundamentalUIComponent element) => ContextOf(element).Dispatcher;

    /// <summary>The context of the tree of <paramref name="element"/>; its root given one if the tree is in none.</summary>
    public static IUIContext ContextOf(IFundamentalUIComponent element)
    {
        if (element.UIContext is { } context)
        {
            return context;
        }

        // The top of what the element inherits from: a context given there reaches it.
        var root = element;
        while (root.InheritanceParent is IFundamentalUIComponent parent)
        {
            root = parent;
        }

        // The test's application's context, as a window of it would give; the tests' own where there is none.
        var given = Context;
        ((FundamentalUIComponent)root).UIContext = given;
        return given;
    }

    /// <summary>Makes the calling thread the loop thread of <see cref="Context"/> until disposed, as the loop's own thread
    /// is: what a test builds there that is no element - a brush, a drawing of a dictionary - is of that context.
    /// </summary>
    public static System.IDisposable AsLoopThread()
    {
        var before = System.Threading.SynchronizationContext.Current;
        System.Threading.SynchronizationContext.SetSynchronizationContext(Context.SynchronizationContext);
        return new Restore(before);
    }

    private sealed class Restore(System.Threading.SynchronizationContext before) : System.IDisposable
    {
        public void Dispose() => System.Threading.SynchronizationContext.SetSynchronizationContext(before);
    }
}
