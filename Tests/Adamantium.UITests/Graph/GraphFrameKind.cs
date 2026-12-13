using Adamantium.Mathematics;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Core.Media;

namespace Adamantium.UITests.Graph;

/// <summary>A sort of frame an application offers, making <see cref="GraphFrame"/>s.</summary>
public sealed class GraphFrameKind : ICanvasFrameKind
{
    public GraphFrameKind(string kind, Brush color = null)
    {
        Kind = kind;
        Color = color;
    }

    public GraphFrameKind(string kind, Color color) : this(kind, new SolidColorBrush(color))
    {
    }

    public string Kind { get; }

    public string Title => Kind;

    public Brush Color { get; }

    public ICanvasFrame Make() => new GraphFrame { Kind = Kind };
}
