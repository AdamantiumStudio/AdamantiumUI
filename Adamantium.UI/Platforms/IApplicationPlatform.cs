using System;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Platforms;

/// <summary>The application's connection to the window system: its windows' system messages, pumped on the window system's thread
/// (<see cref="Run"/>), and the work queued to that thread (<see cref="IWindowSystem"/>).</summary>
public interface IApplicationPlatform : IWindowSystem
{
    /// <summary>Pumps the window system's messages and the work queued to it on the calling thread, until
    /// <paramref name="token"/> is canceled: a connection with no frame loop of its own on its thread - the splash's.
    /// </summary>
    void Run(CancellationToken token);

    /// <summary>Has <paramref name="frame"/> called for every frame where the window system itself runs the loop, as a
    /// browser does: it gives how long the next may wait if nothing wakes it, or null to have no more, which ends the
    /// task.</summary>
    Task RunFramesAsync(Func<TimeSpan?> frame) =>
        throw new PlatformNotSupportedException("The application runs its own loop here.");

    /// <summary>Calls <paramref name="run"/>, the application from start to end, on the calling thread. Where the
    /// system takes that thread and starts the application itself, this never returns.</summary>
    void Launch(Action run) => run();

    /// <summary>What the connection does once as the application's loop starts on its thread: its menu, its activation,
    /// its timers' resolution.</summary>
    void BeginRunning()
    {
    }

    /// <summary>What the connection undoes as the application's loop ends.</summary>
    void EndRunning()
    {
    }

    /// <summary>Handles every message and every piece of queued work waiting now, without waiting for more.</summary>
    void PumpPending();

    /// <summary>Waits up to <paramref name="timeout"/> for a message, queued work or <see cref="Wake"/>, and handles what
    /// came; <see cref="Timeout.InfiniteTimeSpan"/> waits without end.</summary>
    void WaitForMessages(TimeSpan timeout);

    /// <summary>Ends a wait of <see cref="WaitForMessages"/> from any thread.</summary>
    void Wake();

    /// <summary>Raised every <see cref="ModalLoopTickPeriod"/> while a loop of the window system's own holds its thread -
    /// a window moved or sized, a drag, a menu: the application's frames go on from here meanwhile.</summary>
    event Action ModalLoopTick;

    /// <summary>How often <see cref="ModalLoopTick"/> is raised: the period of the application's loop.</summary>
    TimeSpan ModalLoopTickPeriod { get; set; }

    /// <summary>Whether work queued to the window system's thread is still waiting or running.</summary>
    bool HasPendingWork { get; }

    /// <summary>Waits on the application's own thread, while it starts, for <paramref name="task"/> to end, however it
    /// ends. Where the splash window lives on that thread, what happened to it is answered meanwhile, and before a task
    /// already over.</summary>
    /// <exception cref="OperationCanceledException"><paramref name="token"/> was canceled first.</exception>
    void Wait(Task task, CancellationToken token) => Task.WaitAny([task], token);

    /// <summary>Waits up to <paramref name="timeout"/> for <paramref name="task"/> to end, however it ends; on the
    /// application's own thread, where the platform needs it, what is asked of that thread is done meanwhile.</summary>
    /// <returns>Whether <paramref name="task"/> ended in time.</returns>
    bool WaitAnswering(Task task, TimeSpan timeout) => Task.WaitAny([task], timeout) == 0;

    /// <summary>The native handle of the OS-topmost window at a physical desktop point, or zero when unknown;
    /// click-through windows are skipped.</summary>
    IntPtr WindowFromScreenPoint(Adamantium.UI.Core.PixelPoint point);
}