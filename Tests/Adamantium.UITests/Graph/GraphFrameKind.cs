using Adamantium.Mathematics;
using Adamantium.UI.Controls.Canvases;

namespace Adamantium.UITests.Graph;

/// <summary>A sort of frame an application offers, making <see cref="GraphFrame"/>s.</summary>
public sealed class GraphFrameKind : ICanvasFrameKind
{
    public GraphFrameKind(string kind, Color? color = null)
    {
        Kind = kind;
        Color = color;
    }

    public string Kind { get; }

    public string Title => Kind;

    public Color? Color { get; }

    public ICanvasFrame Make() => new GraphFrame { Kind = Kind };
}
