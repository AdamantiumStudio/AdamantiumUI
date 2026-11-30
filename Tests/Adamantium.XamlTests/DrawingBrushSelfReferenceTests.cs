using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Drawings;
using Adamantium.UI.Core.Media.Imaging;
using NUnit.Framework;

namespace Adamantium.XamlTests;

// A drawing brush whose drawing is painted with that same brush - a cycle markup can write - is made, changed,
// snapshot for drawing and copied without going round it. Drawn, its own fill bakes blank: checked live on llvmpipe.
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
    public void Made()
    {
        var (brush, drawing) = Cycle();

        Assert.That(((DrawingImage)brush.ContentSource).Drawing, Is.SameAs(drawing));
    }

    [Test]
    public void Changed()
    {
        var (brush, drawing) = Cycle();
        var told = 0;
        ((DrawingImage)brush.ContentSource).Changed += (_, _) => told++;

        drawing.Geometry = new RectangleGeometry(new Rect(0, 0, 32, 32));

        Assert.That(told, Is.GreaterThan(0).And.LessThan(10), "told of the change, and not round and round");
    }

    [Test]
    public void SnapshotForDrawing()
    {
        var (brush, drawing) = Cycle();

        brush.ForRendering();

        Assert.That(((DrawingBrush)brush.Snapshot).Drawing, Is.SameAs(drawing));
    }

    [Test]
    public void Copied()
    {
        var (brush, drawing) = Cycle();

        var copy = (DrawingBrush)brush.Copy();

        Assert.That(copy.Drawing, Is.SameAs(drawing));
    }
}
