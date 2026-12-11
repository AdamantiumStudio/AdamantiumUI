using System;
using System.Threading.Tasks;

namespace Adamantium.UI.Core.Dispatcher;

/// <summary>A connection to the window system: the thread pumping the system's messages for the windows shown through it,
/// and the work queued to that thread. The trees' thread is their dispatcher's (<see cref="IDispatcher"/>): the
/// application's windows are worked on this one, a scene's controls on another.</summary>
public interface IWindowSystem
{
    /// <summary>Whether the calling thread is the one pumping this connection's messages.</summary>
    bool CheckAccess();

    /// <summary>Throws unless the calling thread is the window system's: what talks to the system's windows runs there.
    /// </summary>
    void VerifyAccess()
    {
        if (!CheckAccess())
        {
            throw new InvalidOperationException(
                "Windows are shown and closed on their window system's thread: use their WindowSystem.");
        }
    }

    /// <summary>Queues <paramref name="action"/> to the window system's thread, at <paramref name="priority"/>.</summary>
    void Invoke(Action action, DispatcherPriority priority = DispatcherPriority.Normal);

    /// <summary>Queues <paramref name="action"/> to the window system's thread; the task ends with it.</summary>
    Task InvokeAsync(Action action, DispatcherPriority priority = DispatcherPriority.Normal);

    /// <summary>Answers <paramref name="question"/> on the window system's thread: at once when asked there - the task
    /// already ended, so waiting on it never waits for this thread - else queued to it.</summary>
    Task<T> AskAsync<T>(Func<T> question)
    {
        if (CheckAccess())
        {
            try
            {
                return Task.FromResult(question());
            }
            catch (Exception exception)
            {
                return Task.FromException<T>(exception);
            }
        }

        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Invoke(() =>
        {
            try
            {
                answer.SetResult(question());
            }
            catch (Exception exception)
            {
                answer.SetException(exception);
            }
        });
        return answer.Task;
    }
}
