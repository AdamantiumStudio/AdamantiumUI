using System;

namespace Adamantium.UI.Core.Dispatcher;

public static class DispatcherLoopExtensions
{
    /// <summary>Queues <paramref name="action"/> for the next frame of <paramref name="loop"/>; with no loop - what made
    /// the caller ran on none - runs it now.</summary>
    public static void PostOrRun(this DispatcherLoop loop, Action action)
    {
        if (loop != null)
        {
            loop.Post(action);
            return;
        }

        action();
    }
}
