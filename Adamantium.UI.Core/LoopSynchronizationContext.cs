using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Core;

/// <summary>
/// A loop thread's synchronization context: what follows an <c>await</c> there goes on there, posted to its
/// <see cref="Loop"/>, and not on the thread pool - the visual tree is the loop thread's alone. The dispatcher's context
/// belongs to the thread pumping the system's messages, another thread. Never wait on a task synchronously on the loop
/// thread: what that task awaits comes back to the loop, which is busy waiting.
/// </summary>
public sealed class LoopSynchronizationContext(DispatcherLoop loop) : SynchronizationContext
{
    /// <summary>The loop whose thread this context is installed on.</summary>
    public DispatcherLoop Loop { get; } = loop ?? throw new ArgumentNullException(nameof(loop));

    public override void Post(SendOrPostCallback callback, object state)
    {
        ArgumentNullException.ThrowIfNull(callback);
        Loop.Post(() => callback(state));
    }

    /// <summary>Runs <paramref name="callback"/> on the loop thread and waits for it: at once on the loop thread itself.
    /// </summary>
    public override void Send(SendOrPostCallback callback, object state)
    {
        ArgumentNullException.ThrowIfNull(callback);
        if (Loop.IsLoopThread)
        {
            callback(state);
            return;
        }

        using var done = new ManualResetEventSlim(false);
        ExceptionDispatchInfo failure = null;
        Loop.Post(() =>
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
