namespace Adamantium.UI.Core.Controls;

/// <summary>How a <see cref="ContentControl"/> animates the swap from the old content to the new one.</summary>
public enum ContentTransition
{
    /// <summary>No animation - the new content replaces the old immediately.</summary>
    None,

    /// <summary>New content slides in from the right; the old content slides out to the left.</summary>
    SlideLeft,

    /// <summary>New content slides in from the left; the old content slides out to the right.</summary>
    SlideRight,

    /// <summary>New content slides in from below; the old content slides out upward.</summary>
    SlideUp,

    /// <summary>New content slides in from above; the old content slides out downward.</summary>
    SlideDown,

    /// <summary>The old and the new content are two faces of a cube turning left: the new one comes round from the right.
    /// </summary>
    CubeLeft,

    /// <summary>A cube turning right: the new content comes round from the left.</summary>
    CubeRight,

    /// <summary>A cube turning up: the new content comes round from below.</summary>
    CubeUp,

    /// <summary>A cube turning down: the new content comes round from above.</summary>
    CubeDown,
}
