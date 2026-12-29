using System;
using System.Threading;

namespace Adamantium.UI.Platforms.Apple;

/// <summary>Whether anything still looks at a window's elements: once an assistive technology has asked, it is told of
/// what changes, but not after it is switched off.</summary>
/// <param name="isAssistiveTechnologyOn">Whether one that waits to be told is on.</param>
/// <param name="clock">What tells how long nothing was asked.</param>
internal sealed class AssistiveAttention(Func<bool> isAssistiveTechnologyOn, TimeProvider clock)
{
    private static readonly TimeSpan QuietFor = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(30);

    private long _askedAt = clock.GetTimestamp();
    private long _checkedAt = clock.GetTimestamp();
    private bool _isQuiet;

    /// <summary>A question came; any thread.</summary>
    public void TakeQuestion() => Volatile.Write(ref _askedAt, clock.GetTimestamp());

    /// <summary>Whether nothing was asked for a minute and no assistive technology is on - looked at every half minute
    /// at most, so one switched on is told again within it; a question ends the quiet at once. On the loop.</summary>
    public bool IsQuiet()
    {
        var now = clock.GetTimestamp();
        if (clock.GetElapsedTime(Volatile.Read(ref _askedAt), now) < QuietFor)
        {
            return _isQuiet = false;
        }

        if (clock.GetElapsedTime(_checkedAt, now) < CheckEvery)
        {
            return _isQuiet;
        }

        _checkedAt = now;
        return _isQuiet = !isAssistiveTechnologyOn();
    }
}
