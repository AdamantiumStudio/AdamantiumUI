using System;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.WebView;

/// <summary>The dispatcher of the process's application, where what CEF tells that concerns no one view is taken in -
/// its engine, its scripts' calls, its accessibility answers. What concerns one view goes to that view's dispatcher.
/// </summary>
internal static class ApplicationDispatcher
{
    /// <summary>The application's dispatcher; none before it has one.</summary>
    private static IDispatcher Current => UIAppContext.Current?.Dispatcher;

    /// <summary>Whether the calling thread is the application's UI thread - or none works yet, and any thread is.</summary>
    public static bool IsCurrent => Current is not { IsLoopThread: false };

    /// <summary>Queues work for the next frame; at once with no dispatcher.</summary>
    public static void Post(Action action)
    {
        if (Current is { } dispatcher)
        {
            dispatcher.Post(action);
            return;
        }

        action();
    }

    /// <summary>Queues work for the moment the UI thread is between frames; at once with no dispatcher.</summary>
    public static void PostBetweenFrames(Action action)
    {
        if (Current is { } dispatcher)
        {
            dispatcher.PostBetweenFrames(action);
            return;
        }

        action();
    }
}
