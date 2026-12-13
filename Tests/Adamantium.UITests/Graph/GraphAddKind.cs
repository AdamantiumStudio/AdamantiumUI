using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Core.Media;

namespace Adamantium.UITests.Graph;

/// <summary>The one kind of node a frame test needs: "Add", making plain <see cref="GraphNode"/>s.</summary>
public sealed class GraphAddKind : ICanvasNodeKind
{
    public string Kind => "Add";

    public string Title => Kind;

    public Brush Accent => null;

    public ICanvasNodeSpecialization Create() => null;

    public ICanvasNode Make() => new GraphNode { Kind = Kind, Title = Kind };
}
