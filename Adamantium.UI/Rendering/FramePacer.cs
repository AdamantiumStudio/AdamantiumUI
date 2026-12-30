using System;
using System.Diagnostics;

namespace Adamantium.UI.Rendering;

/// <summary>When a window's next frame is due: on every beat of a steady rate, else after news no sooner than the
/// maximum allows and, still, after the minimum period - never without one. Times are <see cref="Stopwatch"/> ticks.
/// </summary>
internal sealed class FramePacer
{
    /// <summary>No frame is due.</summary>
    public const long Never = long.MaxValue;

    private const int LateShare = 4;
    private static readonly long LongestPeriod = Stopwatch.Frequency * 3600;

    private volatile Rates _rates = new(0, 0, 0);
    private long _last = long.MinValue;
    private long _looked = long.MinValue;
    private long _beat;
    private Rates _beatRates;

    private sealed record Rates(long Steady, long Shortest, long Longest);

    /// <summary>The rates in hertz; 0 is no steady rate, no minimum, no maximum. From any thread.</summary>
    public void SetRates(double steady, double minimum, double maximum)
    {
        var (beat, shortest, longest) = (Period(steady), Period(maximum), Period(minimum));
        var rates = _rates;
        if (rates.Steady == beat && rates.Shortest == shortest && rates.Longest == longest)
        {
            return;
        }

        _rates = new Rates(beat, shortest, longest);
    }

    /// <summary>When the next frame is due; at or before <paramref name="now"/> when due now, <see cref="Never"/> when
    /// none is.</summary>
    public long Due(long now, bool news)
    {
        var rates = _rates;
        if (_last == long.MinValue)
        {
            return now;
        }

        if (rates.Steady > 0)
        {
            return ReferenceEquals(rates, _beatRates) ? _beat : _last + rates.Steady;
        }

        var shortest = Shortest(rates);
        if (news)
        {
            return _last + shortest;
        }

        return rates.Longest > 0 ? _last + rates.Longest : Never;
    }

    /// <summary>When to look whether a frame awaited from elsewhere is done: as often as news is shown;
    /// <see cref="Never"/> at a steady rate, whose own frames show it.</summary>
    public long LookDue(long now)
    {
        var rates = _rates;
        if (rates.Steady > 0)
        {
            return Never;
        }

        return _last == long.MinValue ? now : Math.Max(_last, _looked) + Shortest(rates);
    }

    /// <summary>Looked at <paramref name="now"/>, the look due at <paramref name="due"/>, and nothing was
    /// done.</summary>
    public void Looked(long now, long due) => _looked = Beat(now, due, Shortest(_rates));

    /// <summary>A frame due at <paramref name="due"/> was drawn at <paramref name="now"/>.</summary>
    public void Drew(long now, long due)
    {
        var rates = _rates;
        if (rates.Steady > 0)
        {
            var steady = rates.Steady;
            _beat = !ReferenceEquals(rates, _beatRates) || now - _beat >= steady ? now + steady : _beat + steady;
            _beatRates = rates;
        }

        _last = _last == long.MinValue ? now : Beat(now, due, Shortest(rates));
    }

    // A little late, the next is counted from when this was due, so that the rate holds.
    private static long Beat(long now, long due, long shortest) =>
        shortest > 0 && due <= now && now - due < shortest / LateShare ? due : now;

    private static long Shortest(Rates rates) =>
        rates.Longest > 0 ? Math.Min(rates.Shortest, rates.Longest) : rates.Shortest;

    private static long Period(double hertz) =>
        hertz > 0 && !double.IsInfinity(hertz)
            ? (long)Math.Min(Math.Round(Stopwatch.Frequency / hertz), LongestPeriod)
            : 0;
}
