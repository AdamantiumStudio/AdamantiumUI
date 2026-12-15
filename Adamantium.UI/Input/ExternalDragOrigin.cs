namespace Adamantium.UI.Input;

/// <summary>Where a drag over a root of ours, run by another loop, comes from.</summary>
internal enum ExternalDragOrigin
{
    /// <summary>Another application's, through the OS: its data are copies, and no modifier means a copy.</summary>
    AnotherApplication,

    /// <summary>Another instance's of this process, as a window's over the scene it shows: its data are live objects,
    /// and no modifier means a move, as in the app.</summary>
    ThisProcess
}
