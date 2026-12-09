namespace Adamantium.UI.Controls;

/// <summary>What the title bar's maximize button does - a platform convention, so the theme or the application may state
/// it: Windows and Linux maximize the window, macOS takes it to a full screen of its own.</summary>
public enum CaptionMaximizeAction
{
    /// <summary>Maximizes the window, and restores it again.</summary>
    Maximize,

    /// <summary>Takes the window to a full screen of its own, and back; held with Option (Alt) it maximizes, as on macOS.
    /// </summary>
    FullScreen
}
