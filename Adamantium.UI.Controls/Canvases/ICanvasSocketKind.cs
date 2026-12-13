namespace Adamantium.UI.Controls.Canvases;

/// <summary>One kind a socket may carry and how it looks; the look belongs to the kind, so sockets of one kind look alike
/// and so do the wires leaving them.</summary>
public interface ICanvasSocketKind
{
    /// <summary>The word a socket carries - "Number", "Color". Empty means "anything".</summary>
    string Kind { get; }

    /// <summary>What that is painted with - a gradient as well as a color. Null leaves the pin wearing the theme's. A
    /// wire is one color along its length: a gradient's wire takes its first stop's.</summary>
    Adamantium.UI.Core.Media.Brush Color { get; }

    /// <summary>The socket's outline.</summary>
    CanvasSocketShape Shape => CanvasSocketShape.Circle;

    /// <summary>How thick a wire leaving such a socket is, in world units; 0 leaves the wire its own.</summary>
    double WireThickness => 0;

    /// <summary>How a wire leaving such a socket is broken up.</summary>
    CanvasWireDash WireDash => CanvasWireDash.Solid;
}
