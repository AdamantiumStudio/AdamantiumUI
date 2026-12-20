namespace Adamantium.UI.Controls;

/// <summary>How a child of a <see cref="RadialPanel"/> stands at its place.</summary>
public enum RadialAnchor
{
    /// <summary>Centered on its point.</summary>
    Center,

    /// <summary>Hanging from the middle up to its radius, as a clock's hand at the top, turned by itself.</summary>
    Hand,

    /// <summary>Filling the disc of its radius round the middle.</summary>
    Disc,
}
