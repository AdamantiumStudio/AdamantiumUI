using System;
using System.Threading.Tasks;

namespace Adamantium.UI.Core.Dispatcher;

/// <summary>A connection to the desktop: the thread pumping the system's messages for the windows shown through it, and
/// the work queued to that thread. The trees' thread is another one, the dispatcher's (<see cref="IDispatcher"/>).
/// </summary>
public interface IDesktop
{
    /// <summary>Whether the calling thread is the one pumping this connection's messages.</summary>
    bool CheckAccess();

    /// <summary>Throws unless the calling thread is the desktop's: what talks to the system's windows runs there.</summary>
    void VerifyAccess()
    {
        if (!CheckAccess())
        {
            throw new InvalidOperationException("Windows are shown and closed on the desktop's thread: use their Desktop.");
        }
    }

    /// <summary>Queues <paramref name="action"/> to the desktop's thread, at <paramref name="priority"/>.</summary>
    void Invoke(Action action, DispatcherPriority priority = DispatcherPriority.Normal);

    /// <summary>Queues <paramref name="action"/> to the desktop's thread; the task ends with it.</summary>
    Task InvokeAsync(Action action, DispatcherPriority priority = DispatcherPriority.Normal);
}
