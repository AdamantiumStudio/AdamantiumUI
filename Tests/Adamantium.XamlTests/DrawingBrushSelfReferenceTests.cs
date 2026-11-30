using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Drawings;
using NUnit.Framework;

namespace Adamantium.XamlTests;

// A drawing brush whose drawing is painted with that same brush: a cycle markup can write.
[TestFixture]
public class DrawingBrushSelfReferenceTests
{
    private static (DrawingBrush Brush, GeometryDrawing Drawing) Cycle()
    {
        var brush = new DrawingBrush();
        var drawing = new GeometryDrawing { Geometry = new RectangleGeometry(new Rect(0, 0, 16, 16)), Brush = brush };
        brush.Drawing = drawing;
        return (brush, drawing);
    }

    [Test]
    public void Made() => Cycle();

    [Test]
    public void Changed()
    {
        var (_, drawing) = Cycle();
        drawing.Geometry = new RectangleGeometry(new Rect(0, 0, 32, 32));
    }

    [Test]
    public void ForRendering()
    {
        var (brush, _) = Cycle();
        brush.ForRendering();
    }

    [Test]
    public void Copied()
    {
        var (brush, _) = Cycle();
        _ = brush.Copy();
    }
}
