using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Collections;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.UITests;

// A geometry cloned is one of its own: drawn where the original is, under the same transform, and not changed when the
// original is.
[TestFixture]
public class GeometryCloneTests
{
    private static IEnumerable<TestCaseData> Geometries()
    {
        yield return new TestCaseData((Func<Geometry>)Stream).SetName("StreamGeometry");
        yield return new TestCaseData((Func<Geometry>)PathOfEverySegment).SetName("PathGeometry");
        yield return new TestCaseData((Func<Geometry>)(() => new GeometryGroup
        {
            Children = [new RectangleGeometry(new Rect(0, 0, 10, 10)), new EllipseGeometry(new Rect(20, 0, 10, 30))],
            FillRule = FillRule.NonZero,
        })).SetName("GeometryGroup");
        yield return new TestCaseData((Func<Geometry>)(() => Geometry.Combine(new RectangleGeometry(new Rect(0, 0, 10, 10)),
            new RectangleGeometry(new Rect(5, 5, 10, 10)), GeometryCombineMode.Union))).SetName("CombinedGeometry");
        yield return new TestCaseData((Func<Geometry>)(() => new LineGeometry
        {
            StartPoint = new Vector2<double>(1, 2), EndPoint = new Vector2<double>(30, 40),
        })).SetName("LineGeometry");
        yield return new TestCaseData((Func<Geometry>)(() =>
            new EllipseGeometry(new Vector2<double>(10, 10), 8, 4, 30, 200, EllipseType.Sector))).SetName("EllipseGeometry");
        yield return new TestCaseData((Func<Geometry>)(() =>
            new RectangleGeometry(new Rect(2, 3, 20, 10), new CornerRadius(3)))).SetName("RectangleGeometry");
        yield return new TestCaseData((Func<Geometry>)(() =>
            new RegularPolygonGeometry(new Rect(0, 0, 20, 20), 6, 15))).SetName("RegularPolygonGeometry");
    }

    [TestCaseSource(nameof(Geometries))]
    public void AClone_IsDrawnWhereTheOriginalIs_UnderItsTransform(Func<Geometry> make)
    {
        var geometry = make();
        geometry.Transform = new Transform { RotationAngle = 30, TranslateX = 5 };
        geometry.IsClosed = false;

        var clone = geometry.Clone();

        Assert.Multiple(() =>
        {
            Assert.That(clone, Is.Not.SameAs(geometry).And.TypeOf(geometry.GetType()));
            Assert.That(clone.Transform, Is.InstanceOf<MatrixTransform>().And.Not.SameAs(geometry.Transform));
            Assert.That(clone.Transform.Matrix, Is.EqualTo(geometry.Transform.Matrix));
            Assert.That(clone.IsClosed, Is.False, "open as the original");
            Assert.That(Outline(clone), Is.EqualTo(Outline(geometry)));
        });
    }

    // A child's transform is cloned with it: turned in the original, the clone's child stays where it was.
    [Test]
    public void AGroupsClone_KeepsWhereItsChildrenWere_WhenTheirTransformsChange()
    {
        var turn = new Transform();
        var group = new GeometryGroup { Children = [new RectangleGeometry(new Rect(0, 0, 10, 5)) { Transform = turn }] };
        var clone = group.Clone();
        var before = Outline(clone);

        turn.RotationAngle = 90;

        Assert.Multiple(() =>
        {
            Assert.That(((GeometryGroup)clone).Children[0].Transform, Is.Not.SameAs(turn));
            Assert.That(Outline(clone), Is.EqualTo(before));
            Assert.That(Outline(group), Is.Not.EqualTo(before));
        });
    }

    // Every segment's values are copied, not shared: a point of the original moved, the clone keeps its own.
    [Test]
    public void APathsClone_KeepsItsSegments_WhenTheOriginalsMove()
    {
        var geometry = PathOfEverySegment();
        var clone = (PathGeometry)geometry.Clone();
        var before = Outline(clone);

        foreach (var segment in geometry.Figures[0].Segments)
        {
            switch (segment)
            {
                case LineSegment line: line.Point += new Vector2<double>(7, 7); break;
                case PolylineSegment polyline: polyline.Points.Add(new Vector2<double>(90, 90)); break;
                case PolyCubicBezierSegment cubic: cubic.Points[0] += new Vector2<double>(7, 7); break;
            }
        }

        geometry.Figures[0].StartPoint = new Vector2<double>(-50, -50);

        Assert.Multiple(() =>
        {
            Assert.That(Outline(clone), Is.EqualTo(before));
            Assert.That(Outline(geometry), Is.Not.EqualTo(before));
            Assert.That(clone.FillRule, Is.EqualTo(FillRule.NonZero));
        });
    }

    // A group's children are cloned with it: one added to the original is not in the clone.
    [Test]
    public void AGroupsClone_HasChildrenOfItsOwn()
    {
        var group = new GeometryGroup { Children = [new RectangleGeometry(new Rect(0, 0, 10, 10))] };
        var clone = (GeometryGroup)group.Clone();

        group.Children.Add(new RectangleGeometry(new Rect(50, 50, 10, 10)));

        Assert.Multiple(() =>
        {
            Assert.That(clone.Children, Has.Count.EqualTo(1));
            Assert.That(clone.Children[0], Is.Not.SameAs(group.Children[0]));
        });
    }

    private static StreamGeometry Stream()
    {
        var geometry = new StreamGeometry { FillRule = FillRule.NonZero };
        geometry.Open().BeginFigure(new Vector2<double>(0, 0), true, true)
            .LineTo(new Vector2<double>(20, 0), true)
            .ArcTo(new Vector2<double>(20, 20), new Size<double>(10, 10), 0, false, SweepDirection.Clockwise, true)
            .CubicBezierTo(new Vector2<double>(15, 30), new Vector2<double>(5, 30), new Vector2<double>(0, 20), true);
        return geometry;
    }

    private static PathGeometry PathOfEverySegment()
    {
        var figure = new PathFigure { StartPoint = new Vector2<double>(0, 0), IsClosed = true };
        figure.Segments.Add(new LineSegment(new Vector2<double>(20, 0), true));
        figure.Segments.Add(new QuadraticBezierSegment(new Vector2<double>(30, 10), new Vector2<double>(20, 20), true));
        figure.Segments.Add(new ArcSegment(new Vector2<double>(10, 30), new Size<double>(8, 8), 0, false,
            SweepDirection.Clockwise, true));
        figure.Segments.Add(new PolylineSegment([new Vector2<double>(5, 30), new Vector2<double>(0, 25)], true));
        figure.Segments.Add(new PolyCubicBezierSegment(
            [new Vector2<double>(-5, 20), new Vector2<double>(-5, 10), new Vector2<double>(0, 5)], true));
        figure.Segments.Add(new NurbsSegment([new Vector2<double>(2, 3), new Vector2<double>(1, 1)], true, false, 2, true));
        return new PathGeometry { Figures = [figure], FillRule = FillRule.NonZero };
    }

    // The outline as drawn - the transform applied -, rounded so two made the same way compare equal.
    private static List<(double X, double Y)> Outline(Geometry geometry)
    {
        geometry.ProcessGeometry(GeometryType.Outlined);
        return geometry.GetFigures().SelectMany(figure => figure.Points)
            .Select(point => (Math.Round(point.X, 6), Math.Round(point.Y, 6))).ToList();
    }
}
