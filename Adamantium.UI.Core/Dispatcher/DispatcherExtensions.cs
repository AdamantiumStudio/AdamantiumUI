using System;

namespace Adamantium.UI.Core.Dispatcher;

public static class DispatcherExtensions
{
    /// <summary>Queues <paramref name="action"/> for the next frame of <paramref name="dispatcher"/>; with none - what made
    /// the caller ran on none - runs it now.</summary>
    public static void PostOrRun(this IDispatcher dispatcher, Action action)
    {
        if (dispatcher != null)
        {
            dispatcher.Post(action);
            return;
        }

        action();
    }
}
