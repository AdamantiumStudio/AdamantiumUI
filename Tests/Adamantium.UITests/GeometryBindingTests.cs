using Adamantium.Mathematics;
using Adamantium.UI.Controls.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>What a path is drawn from reads the data of the path: its geometry, and the geometries that is made of.
/// </summary>
[TestFixture]
public class GeometryBindingTests
{
    [Test]
    public void AGeometry_AndItsOperands_ReadThePathsData()
    {
        var circle = new EllipseGeometry { RadiusY = 10 };
        circle.SetBinding(nameof(EllipseGeometry.RadiusX), new Binding(nameof(Lens.Radius)));
        var combined = new CombinedGeometry { Geometry1 = circle, Geometry2 = new RectangleGeometry() };
        combined.SetBinding(nameof(CombinedGeometry.GeometryCombineMode), new Binding(nameof(Lens.Mode)));

        var path = new Path { Data = combined, DataContext = new Lens(GeometryCombineMode.Xor, 25) };

        Assert.Multiple(() =>
        {
            Assert.That(combined.GeometryCombineMode, Is.EqualTo(GeometryCombineMode.Xor));
            Assert.That(circle.RadiusX, Is.EqualTo(25));
        });

        path.DataContext = new Lens(GeometryCombineMode.Exclude, 40);

        Assert.Multiple(() =>
        {
            Assert.That(combined.GeometryCombineMode, Is.EqualTo(GeometryCombineMode.Exclude));
            Assert.That(circle.RadiusX, Is.EqualTo(40));
        });
    }

    [Test]
    public void AGeometryReplaced_ReadsThePathsDataNoMore()
    {
        var combined = new CombinedGeometry();
        combined.SetBinding(nameof(CombinedGeometry.GeometryCombineMode), new Binding(nameof(Lens.Mode)));
        var path = new Path { Data = combined, DataContext = new Lens(GeometryCombineMode.Xor, 1) };

        path.Data = null;

        Assert.That(combined.InheritanceParent, Is.Null);
    }

    private sealed record Lens(GeometryCombineMode Mode, double Radius);
}
