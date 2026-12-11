using System;
using System.Threading.Tasks;

namespace Adamantium.UI.Core.Dispatcher;

/// <summary>The desktop of an application shown on none - headless, or under test: what is asked of the desktop's thread
/// runs at once, on the calling one.</summary>
internal sealed class NoDesktop : IDesktop
{
    public bool CheckAccess() => true;

    public void Invoke(Action action, DispatcherPriority priority = DispatcherPriority.Normal) => action();

    public Task InvokeAsync(Action action, DispatcherPriority priority = DispatcherPriority.Normal)
    {
        action();
        return Task.CompletedTask;
    }
}
