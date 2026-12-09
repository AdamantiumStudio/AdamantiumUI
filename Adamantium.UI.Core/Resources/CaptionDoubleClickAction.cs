namespace Adamantium.UI.Core.Resources;

/// <summary>What a double-click on a window's caption does, as the desktop is set: macOS lets the user choose.</summary>
public enum CaptionDoubleClickAction
{
    /// <summary>Maximizes the window, and restores it again.</summary>
    Maximize,

    /// <summary>Minimizes the window.</summary>
    Minimize,

    /// <summary>Nothing.</summary>
    None
}
