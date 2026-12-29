namespace Adamantium.UI.Platforms.Browser;

/// <summary>What the page tells of, in the order of <c>Input</c> in input.js.</summary>
internal enum PageInput
{
    Pointer,
    Wheel,
    KeyDown,
    KeyUp,
    Text,
    CompositionStarted,
    CompositionChanged,
    CompositionEnded,
    FocusGot,
    FocusLost
}
