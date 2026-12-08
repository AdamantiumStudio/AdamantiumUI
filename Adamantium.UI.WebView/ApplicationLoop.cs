using System;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.WebView;

/// <summary>The loop of the process's application, where what CEF tells that concerns no one view is taken in - its
/// engine, its scripts' calls, its accessibility answers. What concerns one view goes to that view's loop.</summary>
internal static class ApplicationLoop
{
    /// <summary>The application's loop; none before it has one.</summary>
    public static DispatcherLoop Loop => UIAppContext.Current?.Dispatcher?.Loop;

    /// <summary>Whether the calling thread is the loop's - or no loop runs yet, and any thread is.</summary>
    public static bool IsCurrent => Loop is not { IsLoopThread: false };

    /// <summary>Queues work for the next frame of the loop; at once with none.</summary>
    public static void Post(Action action)
    {
        if (Loop is { } loop)
        {
            loop.Post(action);
            return;
        }

        action();
    }

    /// <summary>Queues work for the moment the loop is between frames; at once with none.</summary>
    public static void PostBetweenFrames(Action action)
    {
        if (Loop is { } loop)
        {
            loop.PostBetweenFrames(action);
            return;
        }

        action();
    }
}
