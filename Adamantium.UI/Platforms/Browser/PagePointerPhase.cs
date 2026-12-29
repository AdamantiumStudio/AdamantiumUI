namespace Adamantium.UI.Platforms.Browser;

/// <summary>What a pointer did, in the order of <c>Phase</c> in input.js.</summary>
internal enum PagePointerPhase
{
    Move,
    Down,
    Up,
    Leave,
    Cancel
}
