using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Adamantium.UI.Core.Dispatcher;

/// <summary>The dispatcher of a context's trees: the channel their work is posted to, its deduplicated wake tokens, and
/// the thread that works them. It blocks between frames, so an idle window costs nothing; animations are paced by frames
/// instead. Each context of the UI has its own (<see cref="UIContext"/>) - the application's windows one, a scene's
/// controls another - and they never touch.</summary>
public sealed class UIDispatcher : IDispatcher
{
    // Single reader: the loop thread. Unbounded: a posted action must never be dropped.
    private readonly Channel<Action> _pipe =
        Channel.CreateUnbounded<Action>(new UnboundedChannelOptions { SingleReader = true });

    /// <summary>The "there is work" token. Carries no action - reading it IS the wake.</summary>
    private static readonly Action WakeToken = static () => { };

    private int _wakePending;   // 0/1 - at most one wake token is ever queued at a time

    private readonly ConcurrentQueue<Action> _betweenFrames = new();
    private readonly ManualResetEventSlim _betweenFramesArrived = new(false, 0);

    private int _posted;
    private long _requests;
    private long _frameRequests;

    private Thread _loopThread;

    // Ends the wait of a UI thread that waits on its window system, not on this queue; at most once a frame.
    private readonly Action _wakeThread;
    private int _threadWakePending;

    /// <summary>A dispatcher whose UI thread waits on it (<see cref="Wait"/>).</summary>
    public UIDispatcher()
    {
    }

    /// <summary>A dispatcher whose UI thread waits on its window system: <paramref name="wakeThread"/> ends that wait as
    /// work or a frame request arrives.</summary>
    public UIDispatcher(Action wakeThread)
    {
        _wakeThread = wakeThread;
    }

    private void WakeThread()
    {
        if (_wakeThread != null && Interlocked.Exchange(ref _threadWakePending, 1) == 0)
        {
            _wakeThread();
        }
    }
    private int _claimed;

    // The wait a sleep timed out on, saved for the next one: a new wait on the single-reader pipe cancels the one before,
    // which throws on the thread pool every time the loop idles. Only the loop thread sleeps.
    private System.Threading.Tasks.Task<bool> _sleep;

    /// <summary>Whether the calling thread is the one running the loop - the one that last ran <see cref="Drain"/>.
    /// </summary>
    public bool IsLoopThread => ReferenceEquals(Volatile.Read(ref _loopThread), Thread.CurrentThread);

    /// <summary>Whether a thread has claimed this loop (<see cref="Claim"/>): what runs by a timer goes to it from then
    /// on.</summary>
    public bool IsClaimed => Volatile.Read(ref _claimed) != 0;

    /// <summary>Makes the calling thread the loop - before it runs its first frame.</summary>
    public void Claim()
    {
        Volatile.Write(ref _loopThread, Thread.CurrentThread);
        Volatile.Write(ref _claimed, 1);
    }

    /// <summary>The loop has ended: its thread no longer owns it.</summary>
    public void Unclaim() => Volatile.Write(ref _claimed, 0);

    /// <summary>Makes the calling thread the one the loop's trees are worked on - what a layout pass says by running.
    /// </summary>
    public void TakeThisThread() => Volatile.Write(ref _loopThread, Thread.CurrentThread);

    /// <summary>Whether a thread works the loop's trees yet: until one does, every thread may.</summary>
    public bool HasThread => Volatile.Read(ref _loopThread) != null;

    /// <summary>True while a posted action waits for the loop.</summary>
    public bool HasPostedWork => Volatile.Read(ref _posted) > 0;

    /// <summary>How many times the loop has been asked for a frame or handed work so far; a number that moved since a
    /// moment means something asked after it.</summary>
    public long Requests => Interlocked.Read(ref _requests);

    /// <summary>How many times a frame was asked for by <see cref="Request"/>; posted work does not count.</summary>
    public long FrameRequests => Interlocked.Read(ref _frameRequests);

    public Thread UIThread => Volatile.Read(ref _loopThread);

    public bool CheckAccess() => !HasThread || IsLoopThread;

    public void VerifyAccess()
    {
        if (!CheckAccess())
        {
            throw new InvalidOperationException("The object belongs to another thread's UI.");
        }
    }

    public Task InvokeAsync(Action action)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Invoke(() =>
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

    public void Invoke(Action action)
    {
        if (action == null)
        {
            return;
        }

        if (IsClaimed && !IsLoopThread)
        {
            Post(action);
            return;
        }

        action();
    }

    /// <summary>Queues work to run on the loop thread (drained at the start of the next frame). Its arrival is itself a wake.</summary>
    public void Post(Action action)
    {
        Interlocked.Increment(ref _requests);
        Interlocked.Increment(ref _posted);
        if (!_pipe.Writer.TryWrite(action))
        {
            Interlocked.Decrement(ref _posted);
            return;
        }

        WakeThread();
    }

    /// <summary>Queues work another thread is waiting on - a question from an accessibility client: it runs the moment the
    /// loop is between frames, not at the start of the next one. A frame follows it.</summary>
    public void PostAwaited(Action action)
    {
        Interlocked.Increment(ref _posted);
        _betweenFrames.Enqueue(action);
        _betweenFramesArrived.Set();
        Request();
    }

    /// <summary>Queues work that must not wait for a frame - another loop's turn, say: it runs on the loop thread the
    /// moment the loop is between frames, and asks for no frame itself. An idle loop runs it and sleeps on.</summary>
    public void PostBetweenFrames(Action action)
    {
        Interlocked.Increment(ref _requests);
        Interlocked.Increment(ref _posted);
        _betweenFrames.Enqueue(action);
        _betweenFramesArrived.Set();
        Wake();
    }

    /// <summary>Holds the loop thread between frames for <paramref name="milliseconds"/>, running work posted between
    /// frames as it arrives - until the deadline, so work that keeps posting more does not hold the frame back.</summary>
    public void Pause(double milliseconds, CancellationToken token)
    {
        var deadline = Stopwatch.GetTimestamp() + (long)(milliseconds * Stopwatch.Frequency / 1000);
        try
        {
            for (var left = milliseconds; left >= 1.0; left = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), deadline).TotalMilliseconds)
            {
                if (!_betweenFramesArrived.Wait((int)left, token))
                {
                    return;
                }

                _betweenFramesArrived.Reset();
                while (Stopwatch.GetTimestamp() < deadline && RunOneBetweenFrames())
                {
                }

                if (!_betweenFrames.IsEmpty)
                {
                    _betweenFramesArrived.Set();
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Something changed - the loop owes another frame. Idempotent and near-free; safe from any thread.</summary>
    public void Request()
    {
        Interlocked.Increment(ref _frameRequests);
        Interlocked.Increment(ref _requests);
        Wake();
    }

    private void Wake()
    {
        if (Interlocked.Exchange(ref _wakePending, 1) == 0)
        {
            _pipe.Writer.TryWrite(WakeToken);
        }

        WakeThread();
    }

    /// <summary>Runs every posted action in order, on the loop thread, at the start of a frame, then the work posted between
    /// frames that waits - what that work posts again is left for the next pause. A wake token read clears the pending wake,
    /// so anything signaled while this frame runs queues a fresh one and becomes the wake for the next frame - never
    /// swallowed.</summary>
    public void Drain()
    {
        Volatile.Write(ref _loopThread, Thread.CurrentThread);
        Interlocked.Exchange(ref _wakePending, 0);
        Interlocked.Exchange(ref _threadWakePending, 0);
        while (_pipe.Reader.TryRead(out var action))
        {
            if (ReferenceEquals(action, WakeToken))
            {
                Interlocked.Exchange(ref _wakePending, 0);
                continue;
            }

            Interlocked.Decrement(ref _posted);
            try { action(); }
            catch (Exception ex) { Console.WriteLine(ex); }
        }

        RunWaitingBetweenFrames();
    }

    private bool RunOneBetweenFrames()
    {
        if (!_betweenFrames.TryDequeue(out var action))
        {
            return false;
        }

        Interlocked.Decrement(ref _posted);
        try { action(); }
        catch (Exception ex) { Console.WriteLine(ex); }
        return true;
    }

    /// <summary>Blocks the loop thread until work is in the pipe or a frame is asked for, or <paramref name="timeoutMs"/>
    /// elapses; work posted between frames is run meanwhile, and sleeping goes on after it. The timeout is a safety net,
    /// not a schedule: every source that needs a frame writes here, so it only bounds the damage of one nobody thought of
    /// - a late frame rather than a frozen window.</summary>
    public void Wait(int timeoutMs, CancellationToken token)
    {
        var deadline = Stopwatch.GetTimestamp() + timeoutMs * Stopwatch.Frequency / 1000;
        var frames = FrameRequests;
        try
        {
            while (true)
            {
                while (_pipe.Reader.TryPeek(out var first) && ReferenceEquals(first, WakeToken))
                {
                    _pipe.Reader.TryRead(out _);
                    Interlocked.Exchange(ref _wakePending, 0);
                }

                if (FrameRequests != frames || _pipe.Reader.TryPeek(out _))
                {
                    return;
                }

                if (RunWaitingBetweenFrames())
                {
                    continue;
                }

                var left = (int)Math.Ceiling(Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), deadline).TotalMilliseconds);
                if (left <= 0)
                {
                    return;
                }

                // What woke the last sleep may have been read since: ask the pipe again.
                if (_sleep is { IsCompleted: true }) _sleep = null;

                if (_sleep == null)
                {
                    var pending = _pipe.Reader.WaitToReadAsync(token);
                    if (pending.IsCompleted)
                    {
                        pending.GetAwaiter().GetResult();   // observe the result; the items stay in the pipe
                        continue;
                    }

                    // Only allocates when the loop actually goes to sleep - i.e. when the UI is idle, which is exactly when nobody cares.
                    _sleep = pending.AsTask();
                }

                if (!_sleep.Wait(left, token))
                {
                    return;
                }

                _sleep = null;
            }
        }
        catch (OperationCanceledException) { _sleep = null; /* shutting down */ }
        catch (AggregateException) { _sleep = null; /* the wait was canceled */ }
    }

    public bool RunBetweenFrames()
    {
        // The thread takes what woke it: work coming after this wakes it again.
        Interlocked.Exchange(ref _threadWakePending, 0);
        return RunWaitingBetweenFrames();
    }

    private bool RunWaitingBetweenFrames()
    {
        var ran = false;
        for (var waiting = _betweenFrames.Count; waiting > 0 && RunOneBetweenFrames(); waiting--)
        {
            ran = true;
        }

        return ran;
    }
}
