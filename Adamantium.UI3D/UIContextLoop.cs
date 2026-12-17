using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>Work done on a universe's thread as the loop of its UI: what is made there answers there.</summary>
internal static class UIContextLoop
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
