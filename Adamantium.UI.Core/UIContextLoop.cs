namespace Adamantium.UI.Core;

/// <summary>Work done as the loop of a UI context on a thread that runs other work too: a universe's, a page's.</summary>
public static class UIContextLoop
{
    /// <summary>Runs <paramref name="work"/> here as the loop of <paramref name="context"/>.</summary>
    public static void RunAsTheLoop(this IUIContext context, Action work)
    {
        var before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context.SynchronizationContext);
        try
        {
            work();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }
}
