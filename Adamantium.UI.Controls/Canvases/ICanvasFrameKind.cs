using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>One sort of frame an application offers - a comment, or a frame that MEANS something to it, such as the
/// part of a graph that runs once per voice. The catalog is <see cref="NodeGraph.FrameKinds"/>.</summary>
public interface ICanvasFrameKind
{
    /// <summary>The word frames of this sort carry in <see cref="ICanvasFrame.Kind"/>.</summary>
    string Kind { get; }

    /// <summary>What a new frame of this sort says along the top.</summary>
    string Title { get; }

    /// <summary>The outline of frames of this sort that have no color of their own - a gradient as well as a color. Null
    /// wears the theme's.</summary>
    Brush Color { get; }

    /// <summary>A NEW frame of this sort, not yet placed: the frame is the application's object, as a node is.</summary>
    ICanvasFrame Make();
}
