using Adamantium.Mathematics;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A cube transition turns the old and the new content as two faces of a cube: joined at their edge all the way
/// round, the new face coming from the side the cube turns from.</summary>
[TestFixture]
public class ContentCubeTransitionTests
{
    private const double Width = 400;
    private const double Height = 300;

    [TestCase(ContentTransition.CubeLeft)]
    [TestCase(ContentTransition.CubeRight)]
    [TestCase(ContentTransition.CubeUp)]
    [TestCase(ContentTransition.CubeDown)]
    public void TheTwoFaces_StayJoinedAtTheirEdge(ContentTransition direction)
    {
        var horizontal = direction is ContentTransition.CubeLeft or ContentTransition.CubeRight;
        var enterFrom = ContentTransitions.CubeEntryAngle(direction);
        // The new face comes from the right (left, below, above): its near edge meets the old face's far one.
        var comesFromTheEnd = direction is ContentTransition.CubeLeft or ContentTransition.CubeUp;

        foreach (var progress in new[] { 0.0, 0.25, 0.5, 0.75, 1.0 })
        {
            var incoming = Face(horizontal, enterFrom * (1 - progress));
            var outgoing = Face(horizontal, -enterFrom * progress);
            for (var along = 0.0; along <= 1.0; along += 0.5)
            {
                var newEdge = horizontal
                    ? new Vector3F(comesFromTheEnd ? 0 : (float)Width, (float)(Height * along), 0)
                    : new Vector3F((float)(Width * along), comesFromTheEnd ? 0 : (float)Height, 0);
                var oldEdge = horizontal
                    ? new Vector3F(comesFromTheEnd ? (float)Width : 0, (float)(Height * along), 0)
                    : new Vector3F((float)(Width * along), comesFromTheEnd ? (float)Height : 0, 0);
                var a = Vector3F.TransformCoordinate(newEdge, incoming);
                var b = Vector3F.TransformCoordinate(oldEdge, outgoing);
                Assert.That(Vector2.Distance(new Vector2F(a.X, a.Y), new Vector2F(b.X, b.Y)), Is.LessThan(0.01f),
                    $"joined at {progress:P0}, {along:P0} along the edge");
            }
        }
    }

    [TestCase(ContentTransition.CubeLeft)]
    [TestCase(ContentTransition.CubeUp)]
    public void HalfWay_TheNewFace_ShowsOnTheSideItComesFrom(ContentTransition direction)
    {
        var horizontal = direction == ContentTransition.CubeLeft;
        var incoming = Face(horizontal, ContentTransitions.CubeEntryAngle(direction) * 0.5);
        var middle = Vector3F.TransformCoordinate(new Vector3F((float)Width / 2, (float)Height / 2, 0), incoming);

        Assert.That(horizontal ? middle.X : middle.Y, Is.GreaterThan(horizontal ? Width / 2 : Height / 2),
            "the cube turning left brings the new face from the right; turning up, from below");
    }

    // Seen from the front, a cube's near corner is its shared edge: drawn taller than the faces' outer edges, not a room's
    // inside corner.
    [Test]
    public void HalfWay_TheSharedEdge_IsNearerThanTheOuterEdges()
    {
        var enterFrom = ContentTransitions.CubeEntryAngle(ContentTransition.CubeLeft);
        var incoming = Face(true, enterFrom * 0.5);
        var outgoing = Face(true, -enterFrom * 0.5);

        var shared = Tall(incoming, 0);
        var incomingOuter = Tall(incoming, (float)Width);
        var outgoingOuter = Tall(outgoing, 0);

        Assert.Multiple(() =>
        {
            Assert.That(shared, Is.GreaterThan(incomingOuter));
            Assert.That(shared, Is.GreaterThan(outgoingOuter));
            Assert.That(shared, Is.GreaterThan(Height), "nearer than the element's own plane");
        });
    }

    // A face never shows its back: wherever the leaving face is still drawn and the arriving one already is, the eye
    // sees their fronts - not the room behind the page through it.
    [Test]
    public void AFace_IsGone_BeforeItWouldShowItsBack()
    {
        var leavingGoneAt = CubeFace.LeavingBackSideProgress(null);
        var arrivingInFrom = CubeFace.ArrivingFrontSideProgress(null);
        var enterFrom = ContentTransitions.CubeEntryAngle(ContentTransition.CubeLeft);

        Assert.Multiple(() =>
        {
            Assert.That(ShowsFront(Face(true, -enterFrom * leavingGoneAt)), Is.True, "the leaving face, as it goes");
            Assert.That(ShowsFront(Face(true, enterFrom * (1 - arrivingInFrom))), Is.True, "the arriving face, as it comes");
            Assert.That(ShowsFront(Face(true, -enterFrom * 0.99)), Is.False, "precondition: near the end it shows its back");
        });
    }

    // Whether the face is drawn as its front: its corners go round the same way as the element's, not mirrored.
    private static bool ShowsFront(Matrix4x4F face)
    {
        var a = Vector3F.TransformCoordinate(new Vector3F(0, 0, 0), face);
        var b = Vector3F.TransformCoordinate(new Vector3F((float)Width, 0, 0), face);
        var c = Vector3F.TransformCoordinate(new Vector3F(0, (float)Height, 0), face);
        return (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X) > 0;
    }

    // How tall the edge of a face at x stands on the screen.
    private static float Tall(Matrix4x4F face, float x) =>
        Vector3F.TransformCoordinate(new Vector3F(x, (float)Height, 0), face).Y -
        Vector3F.TransformCoordinate(new Vector3F(x, 0, 0), face).Y;

    private static Matrix4x4F Face(bool horizontal, double angle)
    {
        var transform = new Transform();
        CubeFace.Stand(transform, new Vector2<double>(Width / 2, Height / 2), horizontal ? Width : Height);
        if (horizontal)
            transform.RotationY = angle;
        else
            transform.RotationX = angle;
        return transform.Matrix.As<float>();
    }
}
