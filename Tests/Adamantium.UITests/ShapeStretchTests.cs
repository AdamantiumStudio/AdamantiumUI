using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Controls.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Collections;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Rendering;
using Adamantium.UITests.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests;

// A geometry shape under a Stretch fits its geometry to its size as WPF's does: the geometry's bounds scaled - the
// stroke not, and staying inside -, from the top-left; the geometry given is not changed.
[TestFixture]
public class ShapeStretchTests
{
    // A 10 x 20 rectangle at 5,5, as Path data.
    private static RectangleGeometry Tall() => new(new Rect(5, 5, 10, 20));

    // The same box as Tall, as a stream of points.
    private static StreamGeometry TallStream()
    {
        var geometry = new StreamGeometry();
        geometry.Open().BeginFigure(new Vector2<double>(5, 5), true, true).PolylineLineTo(
            [new Vector2<double>(15, 5), new Vector2<double>(15, 25), new Vector2<double>(5, 25)], true);
        return geometry;
    }

    [TestCase(Stretch.Uniform, 20, 40)]
    [TestCase(Stretch.Fill, 40, 40)]
    [TestCase(Stretch.UniformToFill, 40, 80)]
    public void APath_FitsItsGeometryToItsSize(Stretch stretch, double width, double height)
    {
        var data = Tall();
        var path = new DrawnPath { Data = data, Width = 40, Height = 40, Stretch = stretch, Fill = Brushes.Red };

        var drawn = Lay(path, 40, 40);

        Assert.Multiple(() =>
        {
            Assert.That(path.DesiredSize, Is.EqualTo(new Size<double>(40, 40)));
            Assert.That(drawn.X, Is.EqualTo(0).Within(1e-6));
            Assert.That(drawn.Y, Is.EqualTo(0).Within(1e-6));
            Assert.That(drawn.Width, Is.EqualTo(width).Within(1e-6));
            Assert.That(drawn.Height, Is.EqualTo(height).Within(1e-6));
            Assert.That(data.Transform, Is.Null, "the geometry given is not changed");
            Assert.That(data.Bounds, Is.EqualTo(new Rect(5, 5, 10, 20)));
        });
    }

    // The stroke keeps its thickness and stays inside: the geometry scaled into the size less the stroke.
    [Test]
    public void AStrokedPath_KeepsItsStrokeInside()
    {
        var path = new DrawnPath
        {
            Data = new RectangleGeometry(new Rect(0, 0, 10, 10)), Width = 40, Height = 40, Stretch = Stretch.Uniform,
            Stroke = Brushes.Red, StrokeThickness = 4
        };

        var drawn = Lay(path, 40, 40);

        Assert.Multiple(() =>
        {
            Assert.That(drawn, Is.EqualTo(new Rect(2, 2, 36, 36)).Using<Rect>(Near));
            Assert.That(path.GetPen().Thickness, Is.EqualTo(4));
        });
    }

    // With no size of its own and room one way only, it takes the room it has and keeps its proportion.
    [Test]
    public void APathWithRoomOneWayOnly_KeepsItsProportion()
    {
        var path = new DrawnPath { Data = Tall(), Stretch = Stretch.Uniform, Fill = Brushes.Red };

        path.Measure(new Size<double>(40, double.PositiveInfinity));

        Assert.That(path.DesiredSize, Is.EqualTo(new Size<double>(40, 80)));
    }

    // Filling past its size - UniformToFill - it keeps the size it was given, in room without bounds too.
    [Test]
    public void APathFillingPastItsSize_KeepsTheSizeItWasGiven()
    {
        var path = new DrawnPath { Data = Tall(), Width = 40, Height = 40, Stretch = Stretch.UniformToFill, Fill = Brushes.Red };

        path.Measure(new Size<double>(double.PositiveInfinity, double.PositiveInfinity));

        Assert.That(path.DesiredSize, Is.EqualTo(new Size<double>(40, 40)));
    }

    // Laid out bigger than it measured - stretched by its alignment - it fits the slot it was given.
    [Test]
    public void APath_FitsTheSlotItIsArrangedIn()
    {
        var path = new DrawnPath { Data = Tall(), Stretch = Stretch.Fill, Fill = Brushes.Red };
        path.Measure(new Size<double>(20, 20));

        path.Arrange(new Rect(0, 0, 60, 30));

        Assert.That(Bounds(path.Drawn), Is.EqualTo(new Rect(0, 0, 60, 30)).Using<Rect>(Near));
    }

    // Without a Stretch it draws its geometry itself, where it was given.
    [Test]
    public void APathWithoutStretch_DrawsItsGeometryItself()
    {
        var data = Tall();
        var path = new DrawnPath { Data = data, Width = 40, Height = 40, Fill = Brushes.Red };

        Lay(path, 40, 40);

        Assert.That(path.Drawn, Is.SameAs(data));
    }

    // One geometry shared by two paths of two sizes: each draws it at its own.
    [Test]
    public void OneGeometry_SharedByTwoPaths_IsDrawnAtTheSizeOfEach()
    {
        var data = Tall();
        var small = new DrawnPath { Data = data, Width = 20, Height = 40, Stretch = Stretch.Fill, Fill = Brushes.Red };
        var big = new DrawnPath { Data = data, Width = 50, Height = 100, Stretch = Stretch.Fill, Fill = Brushes.Red };

        var smallDrawn = Lay(small, 20, 40);
        var bigDrawn = Lay(big, 50, 100);

        Assert.Multiple(() =>
        {
            Assert.That(smallDrawn, Is.EqualTo(new Rect(0, 0, 20, 40)).Using<Rect>(Near));
            Assert.That(bigDrawn, Is.EqualTo(new Rect(0, 0, 50, 100)).Using<Rect>(Near));
        });
    }

    // Its geometry replaced, the new one is drawn fitted.
    [Test]
    public void APathsGeometryReplaced_IsDrawnFitted()
    {
        var path = new DrawnPath { Data = Tall(), Width = 40, Height = 40, Stretch = Stretch.Fill, Fill = Brushes.Red };
        Lay(path, 40, 40);

        path.Data = new RectangleGeometry(new Rect(100, 100, 5, 5));
        var drawn = Lay(path, 40, 40);

        Assert.That(drawn, Is.EqualTo(new Rect(0, 0, 40, 40)).Using<Rect>(Near));
    }

    // Refitted - laid out at another size -, it redraws itself alone: the whole scene is not captured again.
    [Test]
    public void ARefittedPath_DoesNotCaptureTheWholeSceneAgain()
    {
        var path = new DrawnPath { Data = Tall(), Stretch = Stretch.Fill, Fill = Brushes.Red };
        var marks = TreeLoop.MarksOf(path);
        Lay(path, 40, 40);
        marks.Clear();

        var drawn = Lay(path, 60, 30);

        Assert.Multiple(() =>
        {
            Assert.That(drawn, Is.EqualTo(new Rect(0, 0, 60, 30)).Using<Rect>(Near));
            Assert.That(marks.Default.IsTransformUnknown, Is.False, "no re-capture of the whole scene");
        });
    }

    // A stroke shown, and thickened, on a stretched path refits it: room reserved inside for the stroke each time.
    [Test]
    public void AStrokeShownOnAStretchedPath_RefitsIt()
    {
        var path = new DrawnPath
        {
            Data = new RectangleGeometry(new Rect(0, 0, 10, 10)), Width = 40, Height = 40, Stretch = Stretch.Uniform,
            Fill = Brushes.Red
        };
        var bare = Lay(path, 40, 40);

        path.Stroke = Brushes.Blue;
        path.StrokeThickness = 4;
        var stroked = Lay(path, 40, 40);
        path.StrokeThickness = 8;
        var thicker = Lay(path, 40, 40);

        Assert.Multiple(() =>
        {
            Assert.That(bare, Is.EqualTo(new Rect(0, 0, 40, 40)).Using<Rect>(Near));
            Assert.That(stroked, Is.EqualTo(new Rect(2, 2, 36, 36)).Using<Rect>(Near));
            Assert.That(thicker, Is.EqualTo(new Rect(4, 4, 32, 32)).Using<Rect>(Near));
        });
    }

    // UniformToFill draws in a group cut at the shape's edge; the other stretches cut nothing.
    [TestCase(Stretch.UniformToFill, 1)]
    [TestCase(Stretch.Uniform, 0)]
    [TestCase(Stretch.Fill, 0)]
    public void OnlyUniformToFill_IsCutAtTheShapesEdge(Stretch stretch, int groups)
    {
        var path = new DrawnPath { Data = Tall(), Width = 40, Height = 40, Stretch = stretch, Fill = Brushes.Red };
        Lay(path, 40, 40);
        var session = new RecordingDrawingSession();

        path.Draw(session);

        Assert.Multiple(() =>
        {
            Assert.That(session.Groups, Has.Count.EqualTo(groups));
            Assert.That(session.GroupsOpen, Is.Zero, "every group ended");
            Assert.That(session.Groups.Select(group => ((RectangleGeometry)group.Clip).Rect),
                Has.All.EqualTo(new Rect(0, 0, 40, 40)));
            Assert.That(session.Geometries, Has.Count.EqualTo(1));
        });
    }

    // A mesh given as its triangles keeps them, fitted: drawn with no matrix, so a pen keeps its thickness.
    [Test]
    public void AStretchedMesh_KeepsItsTriangles_Fitted()
    {
        var mesh = new MeshGeometry([new(0, 0), new(10, 0), new(0, 10)], [0, 1, 2]);
        var path = new DrawnPath { Data = mesh, Width = 40, Height = 40, Stretch = Stretch.Fill, Fill = Brushes.Red };
        Lay(path, 40, 40);
        var session = new RecordingDrawingSession();

        path.Draw(session);
        var (_, drawn, _, matrix) = session.Geometries.Single();
        drawn.ProcessGeometry(GeometryType.Both);

        Assert.Multiple(() =>
        {
            Assert.That(matrix.IsIdentity, Is.True);
            Assert.That(drawn.TrianglesAreGiven, Is.True);
            Assert.That(drawn.Mesh.Indices, Has.Length.EqualTo(3));
            Assert.That(drawn.Mesh.Points.Max(point => point.X), Is.EqualTo(40).Within(1e-6));
            Assert.That(drawn.Mesh.Points.Max(point => point.Y), Is.EqualTo(40).Within(1e-6));
        });
    }

    // A frozen mesh has let go of its points: it is drawn itself, placed by the fit.
    [Test]
    public void AStretchedFrozenMesh_IsDrawnItself_PlacedByTheFit()
    {
        var mesh = new MeshGeometry([new(0, 0), new(10, 0), new(0, 10)], [0, 1, 2]);
        var path = new DrawnPath { Data = mesh, Width = 40, Height = 40, Stretch = Stretch.Fill, Fill = Brushes.Red };
        Lay(path, 40, 40);
        mesh.Freeze();
        var session = new RecordingDrawingSession();

        path.Draw(session);

        Assert.Multiple(() =>
        {
            Assert.That(session.Geometries.Single().Geometry, Is.SameAs(mesh));
            Assert.That(session.Geometries.Single().Transform.M11, Is.EqualTo(4f));
            Assert.That(session.Geometries.Single().Transform.M22, Is.EqualTo(4f));
        });
    }

    // The curves fills and strokes are drawn from are the fitted points - the stroke made from them, not scaled - and
    // fill by the source's rule.
    [Test]
    public void AStretchedPathsCurves_AreItsPointsFitted_FilledByItsRule()
    {
        var data = TallStream();
        data.FillRule = FillRule.NonZero;
        var path = new DrawnPath { Data = data, Width = 40, Height = 40, Stretch = Stretch.Fill };
        Lay(path, 40, 40);

        var curves = path.Drawn.CurvesForDrawing;
        var points = curves.Curves.SelectMany(curve => new[] { curve.Start, curve.End }).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(Rect.FromPoints(points), Is.EqualTo(new Rect(0, 0, 40, 40)).Using<Rect>(Near));
            Assert.That(curves.FillRule, Is.EqualTo(FillRule.NonZero));
        });
    }

    // A geometry filled again in place - as a Polygon refills its own - is drawn as it is now: cloned again.
    [Test]
    public void AGeometryChangedInPlace_IsDrawnAsItIsNow()
    {
        var data = TallStream();
        var path = new DrawnPath { Data = data, Width = 40, Height = 40, Stretch = Stretch.Fill };
        Lay(path, 40, 40);
        var drawn = path.Drawn;

        data.Open().BeginFigure(new Vector2<double>(0, 0), true, true)
            .PolylineLineTo([new Vector2<double>(10, 10), new Vector2<double>(0, 10)], true);
        var again = (StreamGeometry)path.Drawn;

        Assert.Multiple(() =>
        {
            Assert.That(again, Is.Not.SameAs(drawn), "cloned again");
            Assert.That(again.Figures.Single().Segments.Cast<PolylineSegment>().Single().Points, Has.Count.EqualTo(2),
                "as it is now");
        });
    }

    // An ellipse refitted is drawn at the new size: made from its center and radii, not from where the last fit put it.
    [Test]
    public void AStretchedEllipse_Refitted_IsDrawnAtTheNewSize()
    {
        var path = new DrawnPath
        {
            Data = new EllipseGeometry(new Vector2<double>(5, 5), 5, 5), Stretch = Stretch.Fill, Fill = Brushes.Red,
        };
        Lay(path, 40, 40);

        Assert.That(Lay(path, 80, 60), Is.EqualTo(new Rect(0, 0, 80, 60)).Using<Rect>(Near));
    }

    // A line refitted is one line, at the new size: not added to the one drawn before.
    [Test]
    public void AStretchedLineGeometry_Refitted_IsOneLine()
    {
        var path = new DrawnPath
        {
            Data = new LineGeometry { StartPoint = new Vector2<double>(0, 0), EndPoint = new Vector2<double>(10, 10) },
            Stretch = Stretch.Fill, Stroke = Brushes.Red, StrokeThickness = 2,
        };
        Lay(path, 40, 40);

        Lay(path, 80, 60);

        Assert.That(path.Drawn.Mesh.Contours, Has.Count.EqualTo(1));
    }

    // Laid out again and not yet drawn, a stretched path is hit where it is now fitted, not where it was drawn.
    [Test]
    public void ARefittedPath_IsHitWhereItIsFittedNow()
    {
        var path = new DrawnPath { Data = Tall(), Stretch = Stretch.Fill, Fill = Brushes.Red };
        Lay(path, 40, 40);

        path.Measure(new Size<double>(80, 80));
        path.Arrange(new Rect(0, 0, 80, 80));

        Assert.That(path.HitTestCore(new Vector2<double>(70, 60)), Is.True);
    }

    // Unchanged, the geometry is cloned once: refitted, the clone is drawn under the new fit.
    [Test]
    public void AnUnchangedGeometry_IsClonedOnce_RefittedUnderANewTransform()
    {
        var path = new DrawnPath { Data = Tall(), Stretch = Stretch.Fill, Fill = Brushes.Red };
        Lay(path, 40, 40);
        var drawn = path.Drawn;
        var placed = drawn.Transform;

        var again = path.Drawn;
        var placedAgain = again.Transform;
        Lay(path, 60, 30);
        var refitted = path.Drawn;

        Assert.Multiple(() =>
        {
            Assert.That(again, Is.SameAs(drawn));
            Assert.That(placedAgain, Is.SameAs(placed), "nothing made again for a fit the same");
            Assert.That(refitted, Is.SameAs(drawn));
            Assert.That(refitted.Transform, Is.Not.SameAs(placed));
        });
    }

    // A path's data under a transform of its own - here turned a quarter - is fitted by where it is drawn: the clone's
    // transform is its own and then the fit, though no scale, turn and move in their order make the two.
    [Test]
    public void APathsDataUnderItsOwnTransform_IsFittedByWhereItIsDrawn()
    {
        var own = new Transform { RotationAngle = 90 };
        var data = new RectangleGeometry(new Rect(0, 0, 10, 5)) { Transform = own };
        var path = new DrawnPath { Data = data, Width = 40, Height = 20, Stretch = Stretch.Fill, Fill = Brushes.Red };

        var drawn = Lay(path, 40, 20);

        Assert.Multiple(() =>
        {
            Assert.That(drawn, Is.EqualTo(new Rect(0, 0, 40, 20)).Using<Rect>(Near));
            Assert.That(path.Drawn.Transform, Is.InstanceOf<MatrixTransform>());
            Assert.That(data.Transform, Is.SameAs(own), "the geometry given is not changed");
        });
    }

    // Its own transform changed, the data is cloned again and drawn under it.
    [Test]
    public void APathsDataTransformChanged_IsDrawnUnderIt()
    {
        var own = new Transform();
        var data = new StreamGeometry { Transform = own };
        data.Open().BeginFigure(new Vector2<double>(0, 0), true, true)
            .PolylineLineTo([new Vector2<double>(10, 0), new Vector2<double>(0, 5)], true);
        var path = new DrawnPath { Data = data, Width = 40, Height = 20, Stretch = Stretch.Fill, Fill = Brushes.Red };
        var straight = Corners(path);

        own.RotationAngle = 90;
        var turned = Corners(path);

        // The right angle, at the origin - the first corner -, is drawn in the box's top left; turned a quarter, in
        // another of its corners, the three still in the box's corners.
        Assert.Multiple(() =>
        {
            Assert.That(straight, Is.EqualTo(new[] { (0.0, 0.0), (40.0, 0.0), (0.0, 20.0) }));
            Assert.That(turned, Has.Count.EqualTo(3));
            Assert.That(turned[0], Is.Not.EqualTo((0.0, 0.0)), "the right angle turned away");
            Assert.That(turned.SelectMany(corner => new[] { corner.X, corner.Y }),
                Has.All.Matches<double>(value => value is 0 or 20 or 40));
        });
    }

    private static List<(double X, double Y)> Corners(DrawnPath path)
    {
        Lay(path, 40, 20);
        return path.Drawn.GetFigures().Single().Points
            .Select(point => (Math.Round(point.X, 4) + 0.0, Math.Round(point.Y, 4) + 0.0)).Distinct().ToList();
    }

    [Test]
    public void APolygon_FitsItsPointsToItsSize()
    {
        var polygon = new DrawnPolygon
        {
            Points = new PointsCollection([new(10, 10), new(20, 10), new(15, 30)]),
            Width = 30, Height = 30, Stretch = Stretch.Uniform, Fill = Brushes.Red
        };

        polygon.Measure(new Size<double>(30, 30));
        polygon.Arrange(new Rect(0, 0, 30, 30));

        Assert.That(Bounds(polygon.Drawn), Is.EqualTo(new Rect(0, 0, 15, 30)).Using<Rect>(Near));
    }

    // A line stretched is drawn - and hit - where it is fitted to.
    [Test]
    public void ALine_IsHitWhereItIsFittedTo()
    {
        var line = new Line
        {
            X1 = 0, Y1 = 0, X2 = 10, Y2 = 10, Width = 100, Height = 100, Stretch = Stretch.Fill,
            Stroke = Brushes.Red, StrokeThickness = 2
        };

        line.Measure(new Size<double>(100, 100));
        line.Arrange(new Rect(0, 0, 100, 100));

        Assert.Multiple(() =>
        {
            Assert.That(line.HitTestCore(new Vector2<double>(50, 50)), Is.True, "on the fitted line");
            Assert.That(line.HitTestCore(new Vector2<double>(90, 10)), Is.False, "off it");
        });
    }

    // Its data taken away, a stretched path keeps no fit of it: nothing painted, its geometry drawn none.
    [Test]
    public void AStretchedPathsDataTakenAway_KeepsNoFitOfIt()
    {
        var path = new DrawnPath { Data = Tall(), Width = 40, Height = 40, Stretch = Stretch.Fill, Fill = Brushes.Red };
        Lay(path, 40, 40);

        path.Data = null;
        path.Measure(new Size<double>(40, 40));
        path.Arrange(new Rect(0, 0, 40, 40));

        Assert.That(path.RenderBounds, Is.EqualTo(default(Rect)));
    }

    // A frozen mesh's pen is scaled with it: its stroke is hit as wide as it is drawn.
    [Test]
    public void AStretchedFrozenMesh_IsHitOnItsStrokeAsWideAsItIsDrawn()
    {
        var mesh = new MeshGeometry([new(0, 0), new(10, 0), new(0, 10)], [0, 1, 2],
            [[new(0, 0), new(10, 0), new(0, 10)]]);
        mesh.Freeze();
        var path = new DrawnPath
        {
            Data = mesh, Width = 40, Height = 40, Stretch = Stretch.Fill, Stroke = Brushes.Red, StrokeThickness = 2,
        };
        path.Measure(new Size<double>(40, 40));
        path.Arrange(new Rect(0, 0, 40, 40));

        // Fitted 3.8 times, moved by 1: the top edge at 1, the pen's half 3.8 wide.
        Assert.Multiple(() =>
        {
            Assert.That(path.HitTestCore(new Vector2<double>(20, 4)), Is.True, "within the scaled pen");
            Assert.That(path.HitTestCore(new Vector2<double>(12, 10.5)), Is.False, "past it");
        });
    }

    private static Rect Lay(DrawnPath path, double width, double height)
    {
        path.Measure(new Size<double>(width, height));
        path.Arrange(new Rect(0, 0, width, height));
        return Bounds(path.Drawn);
    }

    // Processed as the renderer processes it: with its triangles where they are given.
    private static Rect Bounds(Geometry geometry)
    {
        geometry.ProcessGeometry(geometry.TrianglesAreGiven ? GeometryType.Both : GeometryType.Outlined);
        return geometry.Bounds;
    }

    private static bool Near(Rect a, Rect b) =>
        Math.Abs(a.X - b.X) < 1e-4 && Math.Abs(a.Y - b.Y) < 1e-4 &&
        Math.Abs(a.Width - b.Width) < 1e-4 && Math.Abs(a.Height - b.Height) < 1e-4;
}
