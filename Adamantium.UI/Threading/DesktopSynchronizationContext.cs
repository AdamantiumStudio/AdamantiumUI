using System.Threading;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Threading;

/// <summary>The synchronization context of a desktop's thread: what follows an <c>await</c> there is queued back to it.
/// </summary>
internal sealed class DesktopSynchronizationContext : SynchronizationContext
{
    private readonly IDesktop desktop;

    public DesktopSynchronizationContext(IDesktop desktop)
    {
        this.desktop = desktop;
        SetWaitNotificationRequired();
    }

    public override void Send(SendOrPostCallback callback, object state) => callback(state);

    public override void Post(SendOrPostCallback callback, object state) => desktop.InvokeAsync(() => callback(state));
}
