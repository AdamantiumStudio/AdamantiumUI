using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A point on the screen found on an element's plane along the line of sight: turned or in perspective, the
/// point it shows there; flat, as the whole inverse finds it.</summary>
[TestFixture]
public class ElementPlaneTests
{
    [Test]
    public void OnAPlaneTurnedInDepth_ThePointShownIsFound()
    {
        var turn = (Matrix4x4.CreateRotationY<double>(double.DegreesToRadians(60)) *
                    Matrix4x4.CreateScale<double>(1, 1, 0.001) *
                    Matrix4x4.CreateTranslation<double>(100, 100, 0.5)).As<float>();
        var shown = Vector3F.TransformCoordinate(new Vector3F(150, 20, 0), turn);

        var found = ElementPlane.TryFindPointUnder(turn, new Vector2<double>(shown.X, shown.Y), out var local);

        Assert.Multiple(() =>
        {
            Assert.That(found, Is.True);
            Assert.That(local.X, Is.EqualTo(150).Within(1e-3));
            Assert.That(local.Y, Is.EqualTo(20).Within(1e-3));
        });
    }

    [Test]
    public void InPerspective_ThePointShownIsFound()
    {
        var values = TransformValues.Identity;
        values.RotationX = 35;
        values.Perspective = 400;
        values.RotationCenterX = 50;
        values.RotationCenterY = 50;
        var tilted = values.ToMatrix().As<float>();
        var shown = Vector3F.TransformCoordinate(new Vector3F(80, 10, 0), tilted);

        ElementPlane.TryFindPointUnder(tilted, new Vector2<double>(shown.X, shown.Y), out var local);

        Assert.Multiple(() =>
        {
            Assert.That(local.X, Is.EqualTo(80).Within(1e-3));
            Assert.That(local.Y, Is.EqualTo(10).Within(1e-3));
        });
    }

    [Test]
    public void FlatTransform_FindsWhatTheWholeInverseFinds()
    {
        var flat = (Matrix4x4.CreateScale<double>(2, 3, 1) * Matrix4x4.CreateRotationZ<double>(0.4) *
                    Matrix4x4.CreateTranslation<double>(30, -12, 0)).As<float>();
        var inverse = Vector3F.TransformCoordinate(new Vector3F(70, 40, 0), Matrix4x4F.Invert(flat));

        ElementPlane.TryFindPointUnder(flat, new Vector2<double>(70, 40), out var local);

        Assert.Multiple(() =>
        {
            Assert.That(local.X, Is.EqualTo(inverse.X).Within(1e-3));
            Assert.That(local.Y, Is.EqualTo(inverse.Y).Within(1e-3));
        });
    }

    [Test]
    public void InPerspective_APointBehindTheEye_IsNotFound()
    {
        var values = TransformValues.Identity;
        values.RotationX = 80;
        values.Perspective = 400;
        values.RotationCenterX = 50;
        values.RotationCenterY = 50;
        var tilted = values.ToMatrix().As<float>();
        // Far along the tilted plane one way is behind the eye: its depth divisor is negative there.
        var behind = new[] { -5000f, 5000f }.Select(y => new Vector3F(50, y, 0))
            .First(point => point.Y * tilted.M24 + point.X * tilted.M14 + tilted.M44 < 0);
        var shown = Vector3F.TransformCoordinate(behind, tilted);

        Assert.That(ElementPlane.TryFindPointUnder(tilted, new Vector2<double>(shown.X, shown.Y), out _), Is.False);
    }

    [Test]
    public void APlaneSeenEdgeOn_CoversNoPoint()
    {
        var edgeOn = Matrix4x4F.Identity;
        edgeOn.M11 = 0;

        Assert.That(ElementPlane.TryFindPointUnder(edgeOn, new Vector2<double>(5, 5), out _), Is.False);
    }
}
