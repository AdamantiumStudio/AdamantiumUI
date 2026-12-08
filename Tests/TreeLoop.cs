using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;

/// <summary>Runs a test's tree as its loop's next frame would, short of layout: the work posted to the loop, then the
/// bindings waiting. A tree built in no instance is given one first - the test's application's, as joining one of its
/// windows would, or a loop of its own.</summary>
internal static class TreeLoop
{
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

        // The test's application's instance, as a window of it would give; a loop of its own where there is none.
        var given = UIAppContext.Current?.Dispatcher ?? new LoopDispatcher();
        ((FundamentalUIComponent)root).Dispatcher = given;
        return given.Loop;
    }
}
