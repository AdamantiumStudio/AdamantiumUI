namespace Adamantium.UI.Core.Input;

/// <summary>An element that says itself where two fingers on a trackpad pan it rather than turn the wheel - whatever it
/// holds under them, which <see cref="Gestures.IsTrackpadPanEnabledProperty"/> does not allow for. One that takes no other
/// gestures stands in no one's way: a pan it declines, and every pinch or rotation, goes on to what holds it.</summary>
public interface ITrackpadPanTarget
{
    /// <summary>Whether a pan over <paramref name="hit"/>, the element itself or one it holds, is its.</summary>
    bool TakesTrackpadPan(IInputComponent hit);
}
