using System;
using System.Threading;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Input;

namespace Adamantium.UITests;

/// <summary>A context of the test's own, its dispatcher on the test's thread: what a tree under <see cref="UIContext"/> posts
/// runs when the test drains it, and what is made or attached under it - a timer, a view over a collection changed
/// on another thread - takes its changes there. Disposed, the thread's context is what it was.</summary>
internal sealed class TestLoop : IDisposable
{
    private readonly SynchronizationContext _before = SynchronizationContext.Current;

    public TestLoop()
    {
        UIContext = IUIContext.Create(Dispatcher, null, null, new DragSession());
        SynchronizationContext.SetSynchronizationContext(UIContext.SynchronizationContext);
        Dispatcher.TakeThisThread();
    }

    /// <summary>The context a tree's root takes, for its tree to be of this context.</summary>
    public IUIContext UIContext { get; }

    public UIDispatcher Dispatcher { get; } = new();

    /// <summary>Runs what was posted, as the loop's next frame would.</summary>
    public void Drain() => Dispatcher.Drain();

    public void Dispose() => SynchronizationContext.SetSynchronizationContext(_before);
}
