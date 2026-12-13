using Adamantium.Mathematics;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>The panel a node's template stands its row sockets with (<see cref="CanvasNode.RowPins"/>): each on the
/// node's edge - an input on the left, an output on the right - level with the middle of the content row it belongs to.
/// Laid over the node's rows, as wide as they are; takes no room of its own.</summary>
public class CanvasNodeRowSocketPanel : Panel
{
    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        var any = new Size<double>(double.PositiveInfinity, double.PositiveInfinity);

        foreach (var child in Children) child.Measure(any);

        return new Size<double>();
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        var node = Node();

        foreach (var child in Children)
        {
            var size = child.DesiredSize;

            if (child is not IFundamentalUIComponent { DataContext: CanvasNodePin pin } || node?.RowOf(pin) is not { } row ||
                row.RenderSize.Height <= 0)
            {
                // A socket whose row is not laid out yet stands nowhere it could be aimed at.
                child.Arrange(new Rect(0, 0, 0, 0));
                continue;
            }

            var middle = row.TranslatePoint(new Vector2<double>(0, row.RenderSize.Height / 2), this);
            var x = pin.IsInput ? 0 : finalSize.Width;

            child.Arrange(new Rect(x - size.Width / 2, middle.Y - size.Height / 2, size.Width, size.Height));
        }

        return finalSize;
    }

    private CanvasNode Node()
    {
        for (var at = VisualParent; at != null; at = at.VisualParent)
        {
            if (at is CanvasNode node) return node;
        }

        return null;
    }
}
