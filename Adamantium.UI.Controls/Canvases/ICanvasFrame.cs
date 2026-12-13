using Adamantium.Mathematics;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>A frame round part of a graph as the application holds it, the counterpart of <see cref="ICanvasNode"/>:
/// the canvas draws a <see cref="CanvasFrameItem"/> for each and keeps the two in step both ways. What stands inside it
/// is decided by where things are - see <see cref="NodeGraph.NodesIn"/>.</summary>
public interface ICanvasFrame : ICanvasPlaced
{
    double Height { get; set; }

    /// <summary>What sort of frame this is in the application's words - the entry of <see cref="NodeGraph.FrameKinds"/>
    /// it was made from. Empty for a plain comment.</summary>
    string Kind { get; set; }

    /// <summary>What it says along the top.</summary>
    string Title { get; set; }

    /// <summary>A longer note about it; empty for none.</summary>
    string Comment { get; set; }

    /// <summary>Its outline color, part of the document. Null wears its kind's, or the theme's.</summary>
    Color? Accent { get; set; }
}
