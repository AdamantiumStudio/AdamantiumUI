using System;
using System.Threading;
using System.Threading.Tasks;

namespace Adamantium.UI.Core.Dispatcher;

/// <summary>Brings work to the thread a context's trees are worked on, and runs that thread's frames: its queue, its
/// wakes, and the thread itself. The window system's thread is another one, its own (<see cref="IWindowSystem"/>).
/// </summary>
public interface IDispatcher
{
    /// <summary>The thread working the trees, once one does; none before.</summary>
    Thread UIThread { get; }

    /// <summary>Whether the calling thread may touch the trees: theirs, or any while no thread works them yet.</summary>
    bool CheckAccess();

    void VerifyAccess();

    /// <summary>Runs <paramref name="action"/> on the trees' thread: at once there, or while no thread works them yet;
    /// queued to it from any other thread.</summary>
    void Invoke(Action action);

    /// <summary>Runs <paramref name="action"/> on the trees' thread as <see cref="Invoke"/> does; the task ends with it.
    /// </summary>
    Task InvokeAsync(Action action);

    /// <summary>Queues <paramref name="action"/> for the start of the next frame, from any thread, its own too. Its
    /// arrival is itself a wake.</summary>
    void Post(Action action);

    /// <summary>Queues work another thread is waiting on - a question from an accessibility client: it runs the moment
    /// the thread is between frames. A frame follows it.</summary>
    void PostAwaited(Action action);

    /// <summary>Queues work that must not wait for a frame: it runs the moment the thread is between frames, and asks for
    /// no frame itself.</summary>
    void PostBetweenFrames(Action action);

    /// <summary>Something changed - another frame is owed. Idempotent and near-free; safe from any thread.</summary>
    void Request();

    /// <summary>True while posted work waits.</summary>
    bool HasPostedWork { get; }

    /// <summary>How many times a frame was asked for or work handed over so far.</summary>
    long Requests { get; }

    /// <summary>How many times a frame was asked for by <see cref="Request"/>; posted work does not count.</summary>
    long FrameRequests { get; }

    /// <summary>Whether the calling thread is the one working the trees - the one that last ran <see cref="Drain"/>.
    /// </summary>
    bool IsLoopThread { get; }

    /// <summary>Whether a thread has claimed the trees (<see cref="Claim"/>): what runs by a timer goes to it from then
    /// on.</summary>
    bool IsClaimed { get; }

    /// <summary>Whether a thread works the trees yet: until one does, every thread may.</summary>
    bool HasThread { get; }

    /// <summary>Makes the calling thread the trees' - before it runs its first frame.</summary>
    void Claim();

    /// <summary>The thread has stopped working the trees.</summary>
    void Unclaim();

    /// <summary>Makes the calling thread the one the trees are worked on - what a layout pass says by running.</summary>
    void TakeThisThread();

    /// <summary>Runs every posted action in order, at the start of a frame, then the work posted between frames.</summary>
    void Drain();

    /// <summary>Runs the work posted between frames that waits now (<see cref="PostAwaited"/>,
    /// <see cref="PostBetweenFrames"/>); whether any ran.</summary>
    bool RunBetweenFrames();

    /// <summary>Blocks the trees' thread until work is posted or a frame is asked for, or
    /// <paramref name="timeoutMs"/> elapses; work posted between frames runs meanwhile.</summary>
    void Wait(int timeoutMs, CancellationToken token);

    /// <summary>Holds the trees' thread between frames for <paramref name="milliseconds"/>, running work posted between
    /// frames as it arrives.</summary>
    void Pause(double milliseconds, CancellationToken token);
}
