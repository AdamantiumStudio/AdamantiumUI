using Adamantium.UI.Core;

namespace Adamantium.UI.Designer.Host;

/// <summary>An element that can be dragged, as it is sent to the client: the rectangles - left, top, width, height -
/// and the margin - left, top, right, bottom - in its panel's units.</summary>
internal sealed class DesignerMovable
{
    public int Line { get; set; }
    public int Column { get; set; }
    public string Type { get; set; }
    public double[] Bounds { get; set; }
    public double[] Slot { get; set; }
    public double[] Margin { get; set; }
    // Where the panel starts in the frame's design space, and how many units of it one of the panel's takes.
    public double[] Origin { get; set; }
    public double[] Scale { get; set; }
    public string Horizontal { get; set; }
    public string Vertical { get; set; }
    public bool Canvas { get; set; }

    /// <summary>Writes <paramref name="element"/> for the client.</summary>
    public static DesignerMovable From(MovableElement element) => new()
    {
        Line = element.Source.Line,
        Column = element.Source.Position,
        Type = element.Type,
        Bounds = Write(element.Bounds),
        Slot = Write(element.Slot),
        Margin = [element.Margin.Left, element.Margin.Top, element.Margin.Right, element.Margin.Bottom],
        Origin = [element.Origin.X, element.Origin.Y],
        Scale = [element.Scale.X, element.Scale.Y],
        Horizontal = element.Horizontal.ToString(),
        Vertical = element.Vertical.ToString(),
        Canvas = element.IsOnCanvas
    };

    private static double[] Write(Rect rect) => [rect.X, rect.Y, rect.Width, rect.Height];
}
