using System;
using System.Runtime.ExceptionServices;
using System.Threading;

namespace Adamantium.UI.Core;

/// <summary>The synchronization context of the thread a UI context's trees are worked on: what follows an
/// <c>await</c> there goes on there, through the context's dispatcher, not on the thread pool; and what has only the
/// thread finds the context here (<see cref="IUIContext.OfThisThread"/>). Never wait on a task synchronously on that
/// thread: what the task awaits comes back to it, busy waiting.</summary>
internal sealed class UISynchronizationContext(IUIContext context) : SynchronizationContext
{
    /// <summary>The UI context whose UI thread this is.</summary>
    public IUIContext Context { get; } = context;

    /// <summary>The context of the calling thread, as the synchronization context installed on it tells.</summary>
    public static IUIContext ContextOfThisThread => (Current as UISynchronizationContext)?.Context;

    public override void Post(SendOrPostCallback callback, object state)
    {
        ArgumentNullException.ThrowIfNull(callback);
        Context.Dispatcher.Post(() => callback(state));
    }

    /// <summary>Runs <paramref name="callback"/> on the trees' thread and waits for it: at once on that thread itself.
    /// </summary>
    public override void Send(SendOrPostCallback callback, object state)
    {
        ArgumentNullException.ThrowIfNull(callback);
        var dispatcher = Context.Dispatcher;
        if (dispatcher.IsLoopThread)
        {
            callback(state);
            return;
        }

        using var done = new ManualResetEventSlim(false);
        ExceptionDispatchInfo failure = null;
        dispatcher.Post(() =>
        {
            try
            {
                callback(state);
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
            finally
            {
                done.Set();
            }
        });
        done.Wait();
        failure?.Throw();
    }

    public override SynchronizationContext CreateCopy() => this;
}
