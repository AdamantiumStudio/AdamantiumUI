namespace Adamantium.UI.Controls;

/// <summary>How a <see cref="Marquee"/> runs text too wide for it.</summary>
public enum MarqueeBehavior
{
    /// <summary>Round and round, as a ribbon: its beginning comes again right after its end, a gap between them, held
    /// each time the beginning is back in place.</summary>
    Loop,

    /// <summary>Held at its beginning, moved until its end shows, held there, and back to its beginning at once.</summary>
    Return,
}
