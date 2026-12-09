using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using System.Threading.Channels;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Media.Animation;

namespace Adamantium.UI.Core.Dispatcher;

/// <summary>A dispatcher's loop: the channel its trees' work is posted to and its deduplicated wake tokens, and the
/// thread that runs it. The loop blocks on it between frames, so an idle window costs nothing; animations are paced by
/// frames instead. Each instance of the UI has its own - the application's windows one, a scene's controls another -
/// and they never touch.</summary>
public sealed class DispatcherLoop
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

    private int _loopThread;
    private int _claimed;

    // The wait a sleep timed out on, kept for the next one: a new wait on the single-reader pipe cancels the one before,
    // which throws on the thread pool every time the loop idles. Only the loop thread sleeps.
    private System.Threading.Tasks.Task<bool> _sleep;

    /// <summary>Whether the calling thread is the one running the loop - the one that last ran <see cref="Drain"/>.
    /// </summary>
    public bool IsLoopThread => Environment.CurrentManagedThreadId == Volatile.Read(ref _loopThread);

    /// <summary>Whether a thread has claimed this loop (<see cref="Claim"/>): what runs by a timer goes to it from then
    /// on.</summary>
    public bool IsClaimed => Volatile.Read(ref _claimed) != 0;

    /// <summary>Makes the calling thread the loop - before it runs its first frame.</summary>
    public void Claim()
    {
        Volatile.Write(ref _loopThread, Environment.CurrentManagedThreadId);
        Volatile.Write(ref _claimed, 1);
    }

    /// <summary>The loop has ended: its thread no longer owns it.</summary>
    public void Unclaim() => Volatile.Write(ref _claimed, 0);

    /// <summary>Makes the calling thread the one the loop's trees are worked on - what a layout pass says by running.
    /// </summary>
    public void TakeThisThread() => Volatile.Write(ref _loopThread, Environment.CurrentManagedThreadId);

    /// <summary>Whether a thread works the loop's trees yet: until one does, every thread may.</summary>
    public bool HasThread => Volatile.Read(ref _loopThread) != 0;

    /// <summary>The loop the calling thread works, as the context a loop installs on its thread tells; none off any
    /// loop. What is made on a loop and answered from other threads - a timer, a store loading on workers - keeps this to
    /// be answered on.</summary>
    public static DispatcherLoop OfThisThread => (SynchronizationContext.Current as LoopSynchronizationContext)?.Loop;

    /// <summary>True while a posted action waits for the loop.</summary>
    public bool HasPostedWork => Volatile.Read(ref _posted) > 0;

    /// <summary>How many times the loop has been asked for a frame or handed work so far; a number that moved since a
    /// moment means something asked after it.</summary>
    public long Requests => Interlocked.Read(ref _requests);

    /// <summary>How many times a frame was asked for by <see cref="Request"/>; posted work does not count.</summary>
    public long FrameRequests => Interlocked.Read(ref _frameRequests);

    public DispatcherLoop()
    {
        Bindings = new BindingUpdateQueue(this);
        RenderMarks = new RenderMarks(this);
        Compositor = new Compositor(this);
        Animations = new AnimationManager(this);
        Requery = new Input.CommandRequery(this);
        Discards = new DiscardQueue(this);
        Parked = new Controls.ParkedVisuals();

        // What the whole process tells - the OS turning dark, the language changing - each instance takes on its own loop,
        // for its own trees.
        ProcessWideChanges.Hear(this);
    }

    /// <summary>The themes of the loop's instance: given by whoever makes the instance, and its own - another instance's
    /// theme changing leaves it as it is.</summary>
    public Resources.IThemeManager ThemeManager { get; set; }

    /// <summary>The resources of the loop's instance, given with its <see cref="ThemeManager"/>.</summary>
    public Resources.IResourceManager ResourceManager { get; set; }

    /// <summary>The values the loop's bindings converted, kept per source.</summary>
    internal ConvertedValues Converted { get; } = new();

    /// <summary>The loop's background builds of views (a deferred content's template), one at a time: a build left behind
    /// is posted for adoption before the next starts, so the next can take up the parked one instead.</summary>
    internal SemaphoreSlim BackgroundBuilds { get; } = new(1, 1);

    /// <summary>The loop's discarded elements, released in batches between its frames.</summary>
    public DiscardQueue Discards { get; }

    /// <summary>The views the loop's instance keeps between visits (<c>x:KeepAlive</c>).</summary>
    public Controls.ParkedVisuals Parked { get; }

    /// <summary>The layout managers of the loop's roots, kept weakly by root so they go with their trees.</summary>
    internal System.Runtime.CompilerServices.ConditionalWeakTable<IUIComponent, LayoutManager> LayoutManagers { get; } =
        new();

    /// <summary>The bindings of the loop's instance that write again when the language changes.</summary>
    internal Localization.LanguageFollowers LanguageFollowers { get; } = new();

    /// <summary>The elements of the loop's instance that asked to follow the OS appearance (<c>ThemeContext.Variant</c>
    /// System), held weakly: restyled on the loop when it changes.</summary>
    internal System.Collections.Generic.List<WeakReference<FundamentalUIComponent>> SystemFollowers { get; } = new();

    /// <summary>The brushes elements of the loop's instance paint with, held weakly: a theme swap here sweeps from them
    /// the elements of this instance that are gone.</summary>
    internal System.Runtime.CompilerServices.ConditionalWeakTable<Media.Brush, object> BrushesWithOwners { get; } = new();

    /// <summary>The loop's ask for its command sources to ask their commands again.</summary>
    internal Input.CommandRequery Requery { get; }

    /// <summary>The loop's animations and tickers, advanced once a frame.</summary>
    public AnimationManager Animations { get; }

    /// <summary>The animations of the loop's instance the render thread plays, and the number of the frame being built.
    /// </summary>
    public Compositor Compositor { get; }

    /// <summary>The render marks of the loop's instance: its scopes, their clear, and its frame.</summary>
    public RenderMarks RenderMarks { get; }

    /// <summary>The loop's bindings waiting to push their values to their targets, applied before each layout pass.
    /// </summary>
    public BindingUpdateQueue Bindings { get; }

    /// <summary>Raised after a layout pass of one of the loop's trees found nothing to do: that tree has settled.</summary>
    public event Action<LayoutManager> LayoutSettled;

    internal void NotifyLayoutSettled(LayoutManager manager) => LayoutSettled?.Invoke(manager);

    /// <summary>Runs work on the loop thread, which owns the trees: at once there, or where no loop runs yet; queued to it
    /// from any other thread (<see cref="Post"/>).</summary>
    public void RunOnLoop(Action action)
    {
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
        }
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
    }

    /// <summary>Runs every posted action in order, on the loop thread, at the start of a frame, then the work posted between
    /// frames that waits - what that work posts again is left for the next pause. A wake token read clears the pending wake,
    /// so anything signaled while this frame runs queues a fresh one and becomes the wake for the next frame - never
    /// swallowed.</summary>
    public void Drain()
    {
        Volatile.Write(ref _loopThread, Environment.CurrentManagedThreadId);
        Interlocked.Exchange(ref _wakePending, 0);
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
