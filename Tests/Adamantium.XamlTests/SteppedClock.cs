using System;

namespace Adamantium.XamlTests;

/// <summary>A clock that goes on only as a test has it: its ticks are TimeSpan's.</summary>
internal sealed class SteppedClock : TimeProvider
{
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public void Advance(TimeSpan by) => _ticks += by.Ticks;

    public override long GetTimestamp() => _ticks;
}
