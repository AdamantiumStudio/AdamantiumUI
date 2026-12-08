using System;
using System.Threading;
using System.Threading.Tasks;

namespace Adamantium.UI.Core.Dispatcher;

/// <summary>A dispatcher that is only a loop: no system messages pumped on a thread of their own - an instance of the UI
/// with no window of the system, such as an application with none or a scene's controls. What is invoked on it runs on its
/// loop's thread: at once there, or while no thread works it yet.</summary>
public sealed class LoopDispatcher : IDispatcher
{
    private CancellationToken _running = new(true);

    public LoopDispatcher()
    {
        MainThread = Thread.CurrentThread;
    }

    public DispatcherLoop Loop { get; } = new();

    public bool IsRunning => !_running.IsCancellationRequested;

    /// <summary>Works the loop on the calling thread until <paramref name="token"/> is canceled: posted work, then a sleep
    /// until more comes or a frame is asked for.</summary>
    public void Run(CancellationToken token)
    {
        _running = token;
        Loop.Claim();
        UIThread = Thread.CurrentThread;
        // What follows an await, and what is made here - a timer - comes back to this loop.
        var before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new LoopSynchronizationContext(Loop));
        try
        {
            while (!token.IsCancellationRequested)
            {
                Loop.Drain();
                Loop.Wait(Timeout.Infinite, token);
            }
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
            Loop.Unclaim();
            _running = new CancellationToken(true);
        }
    }

    public bool CheckAccess() => !Loop.HasThread || Loop.IsLoopThread;

    public void VerifyAccess()
    {
        if (!CheckAccess())
        {
            throw new InvalidOperationException("The object belongs to another thread's UI.");
        }
    }

    public Thread MainThread { get; }

    public Thread UIThread { get; set; }

    public void Invoke(Action action, DispatcherPriority priority = DispatcherPriority.Normal) => Loop.RunOnLoop(action);

    public void Invoke(Delegate action, object args) => Loop.RunOnLoop(() => action?.DynamicInvoke(args));

    public Task InvokeAsync(Action action, DispatcherPriority priority = DispatcherPriority.Normal)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Loop.RunOnLoop(() =>
        {
            try
            {
                action();
                done.SetResult();
            }
            catch (Exception exception)
            {
                done.SetException(exception);
            }
        });
        return done.Task;
    }

    public Task InvokeAsync(Delegate action, object args) => InvokeAsync(() => action?.DynamicInvoke(args));

    public void Post(Action action)
    {
        if (action != null)
        {
            Loop.RunOnLoop(action);
        }
    }
}
