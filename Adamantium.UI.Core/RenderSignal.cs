using System;
using System.Threading;

namespace Adamantium.UI.Core;

/// <summary>Wakes the render thread, which sleeps between frames, for what it draws without the loop.</summary>
public static class RenderSignal
{
    private static readonly SemaphoreSlim Woken = new(0, 1);
    private static int _pending;
    private static int _renderThreads;
    private static Action _wakePage;

    /// <summary>A render thread starts waiting on the signal; without one, a wake goes to the loop.</summary>
    public static void Attach() => Interlocked.Increment(ref _renderThreads);

    /// <summary>What draws on the frames of a page, and never waits, is woken by <paramref name="wake"/>; null ends it.</summary>
    public static void DrawOnPage(Action wake) => Volatile.Write(ref _wakePage, wake);

    public static void Detach() => Interlocked.Decrement(ref _renderThreads);

    /// <summary>Wakes the render thread to look at its windows; with none, <paramref name="dispatcher"/> - the loop of the
    /// windows asking, which draws them then. Safe from any thread.</summary>
    public static void Wake(Dispatcher.IDispatcher dispatcher)
    {
        if (Volatile.Read(ref _wakePage) is { } wakePage)
        {
            wakePage();
            return;
        }

        if (Volatile.Read(ref _renderThreads) == 0)
        {
            dispatcher?.Request();
            return;
        }

        if (Interlocked.Exchange(ref _pending, 1) == 0)
        {
            Woken.Release();
        }
    }

    /// <summary>Blocks the render thread until woken or until <paramref name="timeout"/>; true when woken.</summary>
    public static bool Wait(TimeSpan timeout, CancellationToken token)
    {
        try
        {
            if (!Woken.Wait(timeout, token))
            {
                return false;
            }
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        Interlocked.Exchange(ref _pending, 0);
        return true;
    }
}
