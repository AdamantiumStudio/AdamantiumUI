using System;
using System.Threading;
using Adamantium.ECS;
using Adamantium.Multiverse;

namespace Adamantium.UI3D.Tests;

/// <summary>A universe's watcher that counts the frames asked of it.</summary>
internal sealed class CountingWatcher : IUniverseWatcher
{
    private int _asked;

    public int Asked => Volatile.Read(ref _asked);

    public void Watch(INotifyUniverse watched)
    {
    }

    public void ReleaseWatch(INotifyUniverse watched)
    {
    }

    public void Watch() => Interlocked.Increment(ref _asked);

    public void Watch(int frames) => Interlocked.Increment(ref _asked);

    public void Watch(TimeSpan duration) => Interlocked.Increment(ref _asked);

    public void Invalidate(UniverseOutput output) => Interlocked.Increment(ref _asked);
}
