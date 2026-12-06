using System.Linq;
using Adamantium.UI.Controls.Shapes;
using Adamantium.UI.Core.Media;

namespace Adamantium.UITests;

/// <summary>A polygon whose drawing a test records: the geometry it draws - its points made into one first, as it
/// draws them.</summary>
internal sealed class DrawnPolygon : Polygon
{
    public Geometry Drawn
    {
        get
        {
            var geometry = new StreamGeometry();
            geometry.Open().BeginFigure(Points[0], true, true).PolylineLineTo(Points.Skip(1), true);
            return DrawnPath.DrawnBy(session => DrawOwnStretched(session, Fill, geometry, GetPen()));
        }
    }
}
