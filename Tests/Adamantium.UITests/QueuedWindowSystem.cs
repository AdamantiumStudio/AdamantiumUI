using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UITests;

/// <summary>A window system whose thread is the one that made it, with its queue left for the test to run.</summary>
internal sealed class QueuedWindowSystem : IWindowSystem
{
    private readonly Thread _thread = Thread.CurrentThread;

    public Queue<Action> Queued { get; } = new();

    public bool CheckAccess() => Thread.CurrentThread == _thread;

    public void Invoke(Action action, DispatcherPriority priority = DispatcherPriority.Normal) => Queued.Enqueue(action);

    public Task InvokeAsync(Action action, DispatcherPriority priority = DispatcherPriority.Normal)
    {
        Queued.Enqueue(action);
        return Task.CompletedTask;
    }

    /// <summary>Runs all that is queued, in order.</summary>
    public void RunQueued()
    {
        while (Queued.TryDequeue(out var action))
        {
            action();
        }
    }
}
