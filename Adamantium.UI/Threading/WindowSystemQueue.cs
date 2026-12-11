using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Threading;

/// <summary>The work queued to a connection's window system thread, by priority: the connection is woken as work arrives and runs
/// it on that thread (<see cref="Execute"/>).</summary>
internal sealed class WindowSystemQueue
{
    private Queue<IDispatcherOperation>[] operationQueue = Enumerable
        .Range(0, (int) DispatcherPriority.MaxValue + 1).
        Select(_ => new Queue<IDispatcherOperation>()).ToArray();
    private readonly Action wake;
    private object locker = new object();
    private int pending;

    /// <param name="wake">Wakes the window system's thread to run what was queued.</param>
    public WindowSystemQueue(Action wake)
    {
        this.wake = wake;
    }

    public void Invoke(Action action, DispatcherPriority priority)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));
            
        var operation = new DispatcherOperation(action, priority);
        AddOperation(operation);
    }

    public Task InvokeAsync(Action action, DispatcherPriority priority)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));
            
        var operation = new DispatcherOperation(action, priority);
        AddOperation(operation);
        return operation.Task;
    }
        
    public Task InvokeAsync(Delegate method, object args, int numArgs)
    {
        if (method == null) throw new ArgumentNullException(nameof(method));
            
        var operation = new DispatcherOperation(method, args, numArgs);
        AddOperation(operation);
        return operation.Task;
    }

    /// <summary>Whether an operation is queued or running - work the application has not done yet.</summary>
    public bool HasPending => Volatile.Read(ref pending) > 0;

    // Operations are dequeued under the lock but run outside it, since running foreign code under it can deadlock.
    public void Execute()
    {
        for (var i = (int) DispatcherPriority.MaxValue; i >= (int) DispatcherPriority.MinValue; i--)
        {
            var queue = operationQueue[i];

            while (true)
            {
                IDispatcherOperation operation;

                lock (locker)
                {
                    if (queue.Count == 0) break;

                    operation = queue.Dequeue();
                }

                try
                {
                    operation.Run();
                }
                finally
                {
                    Interlocked.Decrement(ref pending);
                }
            }
        }
    }

    private void AddOperation(IDispatcherOperation operation)
    {
        lock (locker)
        {
            var queue = operationQueue[(int)operation.Priority];
            bool sendNotification = queue.Count == 0;
            queue.Enqueue(operation);
            Interlocked.Increment(ref pending);

            if (sendNotification)
            {
                wake();
            }
        }
            
    }
}