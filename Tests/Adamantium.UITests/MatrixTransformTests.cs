using Adamantium.Mathematics;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.UITests;

// A transform given as its matrix is that matrix - one no scale, turn and move in their order make -, and composes
// on the render thread the same; its values, set, apply after it.
[TestFixture]
public class MatrixTransformTests
{
    // A quarter turn, stretched twice down after it, and moved.
    private static Matrix4x4<double> Given()
    {
        var matrix = Matrix4x4<double>.Identity;
        matrix.M11 = 0;
        matrix.M12 = 2;
        matrix.M21 = -1;
        matrix.M22 = 0;
        matrix.M41 = 3;
        matrix.M42 = 4;
        return matrix;
    }

    [Test]
    public void ItsMatrix_IsTheOneGiven_AsTheCompositorComposesIt()
    {
        var transform = new MatrixTransform(Given());

        Assert.Multiple(() =>
        {
            Assert.That(transform.Matrix, Is.EqualTo(Given()));
            Assert.That(transform.Values.ToMatrix(), Is.EqualTo(Given()));
        });
    }

    [Test]
    public void ItsValuesSet_ApplyAfterTheMatrix()
    {
        var transform = new MatrixTransform(Given()) { TranslateX = 10 };

        var point = Vector2<double>.TransformCoordinate(new Vector2<double>(1, 0), transform.Matrix);

        // (1, 0) through the matrix is (3, 6); then moved 10 across.
        Assert.That(point, Is.EqualTo(new Vector2<double>(13, 6)));
    }
}
