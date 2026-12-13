using System;

namespace Adamantium.UI.Core.Media.Animation;

/// <summary>An easing that holds the start until <see cref="From"/> of the way through and reaches the end at
/// <see cref="To"/>, evenly between: a fade over part of a longer move.</summary>
internal sealed class FadeBetween(double from, double to) : IEasingFunction
{
    /// <summary>How far through the animation the fade starts, 0 to 1.</summary>
    public double From { get; } = from;

    /// <summary>How far through the animation the fade is over, 0 to 1.</summary>
    public double To { get; } = to;

    public double Ease(double progress) =>
        To <= From ? (progress >= To ? 1 : 0) : Math.Clamp((progress - From) / (To - From), 0, 1);
}
