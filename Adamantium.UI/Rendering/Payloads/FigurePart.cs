namespace Adamantium.UI.Rendering.Payloads;

/// <summary>What of a figure a payload draws: an outline in a brush of its own is a payload over the fill's.</summary>
public enum FigurePart
{
    /// <summary>The fill and the outline.</summary>
    Whole,

    /// <summary>The fill, with its outline drawn over it apart.</summary>
    Fill,

    /// <summary>The outline of a figure with no fill, in the payload's brush.</summary>
    Outline,

    /// <summary>The outline over a fill drawn apart, in the payload's brush.</summary>
    OutlineOverFill
}
