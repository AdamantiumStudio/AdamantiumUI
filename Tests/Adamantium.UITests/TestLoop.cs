using System;
using System.Threading;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UITests;

/// <summary>A context of the test's own, its loop on the test's thread: what a tree under <see cref="UIContext"/> posts
/// runs when the test drains it, and what is made or attached under it - a timer, a view over a collection changed
/// on another thread - takes its changes there. Disposed, the thread's context is what it was.</summary>
internal sealed class TestLoop : IDisposable
{
    private readonly SynchronizationContext _before = SynchronizationContext.Current;

    public TestLoop()
    {
        UIContext = new UIContext(Dispatcher, null, null);
        SynchronizationContext.SetSynchronizationContext(new LoopSynchronizationContext(Loop));
        Loop.TakeThisThread();
    }

    /// <summary>The context a tree's root takes, for its tree to be of this loop.</summary>
    public UIContext UIContext { get; }

    public LoopDispatcher Dispatcher { get; } = new();

    public DispatcherLoop Loop => Dispatcher.Loop;

    /// <summary>Runs what was posted, as the loop's next frame would.</summary>
    public void Drain() => Loop.Drain();

    public void Dispose() => SynchronizationContext.SetSynchronizationContext(_before);
}
