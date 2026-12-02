namespace Adamantium.UI.Sandbox.ViewModels;

/// <summary>The printing tab's stands, one shown at a time: a document, a card, and each paint with its own live sample
/// beside what the PDF writer makes of it.</summary>
public enum PrintStand
{
    /// <summary>A sample document of a few pages, printed through the print service.</summary>
    Document,

    /// <summary>A card with a shadow and faded text, printed as it shows.</summary>
    Card,

    Solid,

    /// <summary>Linear and radial gradients, written as vector; conic, printed as a picture.</summary>
    Gradient,

    Mesh,

    Pattern,

    Noise,

    Fractal,

    Image,

    NineSlice,

    Drawing,

    Visual,

    /// <summary>A gradient laid along a stroke's line, or over its bounds.</summary>
    Stroke,

    /// <summary>A backdrop material: of the screen, left off the page.</summary>
    Material,
}
