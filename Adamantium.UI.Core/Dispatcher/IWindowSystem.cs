using System;
using System.Threading.Tasks;

namespace Adamantium.UI.Core.Dispatcher;

/// <summary>A connection to the window system: the thread pumping the system's messages for the windows shown through it,
/// and the work queued to that thread. The trees' thread is another one, the dispatcher's (<see cref="IDispatcher"/>).
/// </summary>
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
}
