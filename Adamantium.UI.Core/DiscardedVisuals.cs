using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Adamantium.UI.Core;

/// <summary>Discards visuals: marks each one and hands it to the discard queue of its instance's loop
/// (<see cref="Dispatcher.DispatcherLoop.Discards"/>), which releases it between frames - one in no instance to the queue
/// of the loop discarding it. One discarded off every loop is released at once, with the others of its call - nothing
/// showed it, and its bindings would otherwise hold their sources.</summary>
public static class DiscardedVisuals
{
    /// <summary>A handler for a released batch. Its own delegate type because the batch is a
    /// <see cref="ReadOnlySpan{T}"/>, and a ref struct cannot be a generic argument - there is no
    /// <c>Action&lt;ReadOnlySpan&lt;T&gt;&gt;</c>.</summary>
    public delegate void DiscardedHandler(ReadOnlySpan<IFundamentalUIComponent> gone);

    /// <summary>Raised once per released batch of any instance, on that instance's loop - what is not an instance's own
    /// yet listens here: the pointer, the tool tip, the application's resources. An instance's own listens to its
    /// queue's <see cref="DiscardQueue.Released"/>. Handlers must not throw; the batch is a span so it cannot be kept.
    /// </summary>
    public static event DiscardedHandler Discarded;

    // The batch an element released alone, in no instance, is counted as: past every instance's count, so no render
    // cache reads it as one it has seen.
    private const long ReleasedAlone = long.MaxValue;

    internal static void Raise(ReadOnlySpan<IFundamentalUIComponent> gone) => Discarded?.Invoke(gone);

    /// <summary>Called by a teardown that has destroyed visuals: a control template being replaced, content being
    /// released. Records the state on each one and queues it; nothing in an instance is released here.</summary>
    public static void Publish(ReadOnlySpan<IFundamentalUIComponent> gone)
    {
        List<FundamentalUIComponent> alone = null;
        foreach (var component in gone)
        {
            if (component is FundamentalUIComponent element && element.MarkDiscardedQueued() == false)
            {
                (alone ??= []).Add(element);
            }
        }

        // All marked before any is released, as a queue's batch is: a parent's release reads its children as gone.
        if (alone != null) ReleaseAlone(CollectionsMarshal.AsSpan(alone));
    }

    /// <summary>The single-element case. The span is over the parameter itself - a local - so this allocates nothing
    /// and needs no shared buffer to go wrong under re-entrancy.</summary>
    public static void Publish(IFundamentalUIComponent gone)
    {
        if (gone == null) return;

        Publish(MemoryMarshal.CreateReadOnlySpan(ref gone, 1));
    }

    /// <summary>Publishes <paramref name="root"/> and everything under it in the visual tree.</summary>
    public static void PublishSubtree(IUIComponent root)
    {
        if (root == null)
        {
            return;
        }

        var gone = new List<IFundamentalUIComponent>();
        Extensions.VisualTreeExtensions.TraverseVisualTree(root, component =>
        {
            if (component is IFundamentalUIComponent fundamental)
            {
                gone.Add(fundamental);
            }
        });
        Publish(CollectionsMarshal.AsSpan(gone));
    }

    /// <summary>Publishes each of <paramref name="roots"/> with everything under it and releases the queues of their
    /// instances at once: for a surface that draws no frames of its own to release between them - the designer, a
    /// headless build.</summary>
    public static void ReleaseNow(IEnumerable<IUIComponent> roots)
    {
        var loops = new HashSet<Dispatcher.DispatcherLoop>(ReferenceEqualityComparer.Instance);
        foreach (var root in roots)
        {
            if (root.Dispatcher?.Loop is { } loop) loops.Add(loop);
            PublishSubtree(root);
        }

        foreach (var loop in loops)
        {
            loop.Discards.DrainAll();
        }
    }

    /// <summary>Releases <paramref name="gone"/>, discarded off every loop, at once as one batch - their own bindings and
    /// behaviors, and whatever listens to <see cref="Discarded"/>.</summary>
    internal static void ReleaseAlone(ReadOnlySpan<FundamentalUIComponent> gone)
    {
        var batch = new IFundamentalUIComponent[gone.Length];
        for (var i = 0; i < gone.Length; i++)
        {
            gone[i].ReleaseFromQueue(ReleasedAlone);
            LayoutManager.ForgetDetached(gone[i]);
            batch[i] = gone[i];
        }

        Raise(batch);
    }
}
