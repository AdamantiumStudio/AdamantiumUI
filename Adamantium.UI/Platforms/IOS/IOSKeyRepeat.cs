using System;
using System.Threading;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Repeats the key held down, which UIKit does only for the text it types: the platform waits no longer than
/// until the next time.</summary>
internal sealed class IOSKeyRepeat(uint delay, uint interval)
{
    private long _due = long.MaxValue;
    private uint _key;
    private Action _press;

    /// <summary>Has <paramref name="press"/> called over and over while the key is held.</summary>
    internal void Start(uint key, Action press)
    {
        _key = key;
        _press = press;
        _due = Environment.TickCount64 + delay;
    }

    /// <summary>The key came up; another one held goes on.</summary>
    internal void Stop(uint key)
    {
        if (key == _key)
        {
            Stop();
        }
    }

    internal void Stop()
    {
        _due = long.MaxValue;
        _press = null;
    }

    /// <summary>How much of <paramref name="timeout"/> may be waited before the key repeats.</summary>
    internal TimeSpan Shorten(TimeSpan timeout)
    {
        if (_press == null)
        {
            return timeout;
        }

        var left = TimeSpan.FromMilliseconds(Math.Max(0, _due - Environment.TickCount64));
        return timeout == Timeout.InfiniteTimeSpan || left < timeout ? left : timeout;
    }

    /// <summary>Presses the key again if its time has come.</summary>
    internal void RepeatIfDue()
    {
        var now = Environment.TickCount64;
        if (_press == null || now < _due)
        {
            return;
        }

        _due = Math.Max(_due, now - interval) + interval;
        _press();
    }
}
