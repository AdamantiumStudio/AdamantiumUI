using Adamantium.Mathematics;
using Adamantium.UI.Core;

namespace Adamantium.UI.Controls;

/// <summary>A scroll area a finger scrolls by its content - see <see cref="FingerScroll"/>.</summary>
internal interface IFingerScrolled : IInputComponent
{
    /// <summary>Whether a finger scrolls it at all.</summary>
    bool IsTouchScrollEnabled { get; }

    /// <summary>What is left of a drag along the axes the content can move on.</summary>
    Vector2<double> LimitToScrollable(Vector2<double> drag);

    /// <summary>Where a hand taking the content now holds it, ends ignored.</summary>
    Vector2<double> GetHandOffset();

    /// <summary>Shows the content where a hand put it, ends ignored.</summary>
    void ShowByHand(Vector2<double> wanted);

    /// <summary>The hand let go at <paramref name="timestamp"/>: a flick it made runs on.</summary>
    void LetGo(uint timestamp);
}
