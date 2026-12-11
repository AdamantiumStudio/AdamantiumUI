using System;
using System.Buffers;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.Threading;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Core;

// Changes a source raises on another thread - a game world's collections, changed on its own loop - carried over to the
// UI thread and applied there in the order they came.
internal sealed class CrossThreadChanges<T>
{
    private ConcurrentQueue<T> _pending;   // made by the first change from another thread: most receivers never see one
    private readonly Action<T> _apply;
    private readonly Action _drain;
    private int _uiThread;
    private int _posted;

    public CrossThreadChanges(Action<T> apply)
    {
        _apply = apply;
        _drain = Drain;
    }

    // The thread attaching the receiver to a source. With the thread of the loop it lives on it is the receiver's: a view
    // is built off the loop and then lives on it, and a change from either is applied at once.
    public void TakeThisThread()
    {
        _uiThread = Environment.CurrentManagedThreadId;
        NoteLoop();
    }

    // The loop of the thread that attached the receiver - told by the context a loop installs on its thread: where it
    // lives when its owner names none. Not learned from a change: the thread raising one may be another instance's loop.
    private IDispatcher _attachedOn;

    private void NoteLoop()
    {
        if (IUIContext.OfThisThread?.Dispatcher is { } here)
        {
            _attachedOn = here;
        }
    }

    // The loop of the element the receiver belongs to - its instance's, once it is in a tree - asked at each change: an
    // element is often built, and its source attached, off the loop it then lives on.
    public Func<IDispatcher> DispatcherOf { get; set; }

    // The loop changes from other threads are posted to.
    private IDispatcher Dispatcher => DispatcherOf?.Invoke() ?? _attachedOn;

    // Queues a change raised on another thread and returns true; on the receiver's own applies what is waiting - it came
    // first - and returns false, for the caller to apply this one. With no loop to carry it to - the receiver is of no
    // instance - applied where it is.
    public bool Defer(T change)
    {
        var dispatcher = Dispatcher;
        if (Environment.CurrentManagedThreadId == _uiThread || dispatcher is not { IsLoopThread: false })
        {
            if (_pending is { IsEmpty: false }) Drain();
            return false;
        }

        if (_pending == null) Interlocked.CompareExchange(ref _pending, new ConcurrentQueue<T>(), null);
        _pending.Enqueue(change);
        Post(dispatcher);
        return true;
    }

    // Queues a change for a later turn of the receiver's loop, even on its own thread - not inside what is under way; with
    // no loop to wait for, applied now.
    public void Later(T change)
    {
        if (Dispatcher is not { } dispatcher)
        {
            _apply(change);
            return;
        }

        if (_pending == null) Interlocked.CompareExchange(ref _pending, new ConcurrentQueue<T>(), null);
        _pending.Enqueue(change);
        Post(dispatcher);
    }

    // Whether changes from another thread wait to be applied: the receiver is behind its source.
    public bool IsWaiting => _pending is { IsEmpty: false };

    // Drops what is waiting: the source was let go of, or read again under its lock and so holds those changes already.
    public void Clear()
    {
        if (_pending is { IsEmpty: false } pending) pending.Clear();
    }

    private void Post(IDispatcher dispatcher)
    {
        if (Interlocked.Exchange(ref _posted, 1) == 0) dispatcher.Post(_drain);
    }

    private void Drain()
    {
        Volatile.Write(ref _posted, 0);
        if (_pending is not { } pending) return;

        try
        {
            while (pending.TryDequeue(out var change)) _apply(change);
        }
        finally
        {
            // One that threw leaves the rest for the next frame rather than for the next change from the other thread.
            if (!pending.IsEmpty && Dispatcher is { } dispatcher) Post(dispatcher);
        }
    }
}

// Holds the lock a source makes and announces its changes under, when it has one: read under it, the source is never
// seen halfway through a change, and no change raised on another thread waits that the reading already holds.
internal readonly struct SourceGate : IDisposable
{
    private readonly object _gate;

    private SourceGate(object gate)
    {
        _gate = gate;
        if (gate != null) Monitor.Enter(gate);
    }

    public static SourceGate Hold(IEnumerable source) =>
        new(source is INotifyCollectionChanged and ICollection collection ? collection.SyncRoot : null);

    // The items of the source held, copied into an array rented from the shared pool (give it back with Return) - so
    // what is done with them happens after the lock is let go, and the source's own thread never waits on it. Null
    // when the source has no lock: it is read as it is.
    public object[] Copy(IEnumerable source, out int count)
    {
        count = 0;
        if (_gate == null) return null;

        var collection = (ICollection)source;
        count = collection.Count;
        var copy = ArrayPool<object>.Shared.Rent(Math.Max(count, 1));
        collection.CopyTo(copy, 0);
        return copy;
    }

    public static void Return(object[] copy)
    {
        if (copy != null) ArrayPool<object>.Shared.Return(copy, clearArray: true);
    }

    public void Dispose()
    {
        if (_gate != null) Monitor.Exit(_gate);
    }
}
