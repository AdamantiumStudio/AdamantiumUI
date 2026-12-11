using System.Threading;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Threading;

/// <summary>The synchronization context of a window system's thread: what follows an <c>await</c> there is queued back to it.
/// </summary>
internal sealed class WindowSystemSynchronizationContext : SynchronizationContext
{
    private readonly IWindowSystem windowSystem;

    public WindowSystemSynchronizationContext(IWindowSystem windowSystem)
    {
        this.windowSystem = windowSystem;
        SetWaitNotificationRequired();
    }

    public override void Send(SendOrPostCallback callback, object state) => callback(state);

    public override void Post(SendOrPostCallback callback, object state) =>
        windowSystem.InvokeAsync(() => callback(state));
}
