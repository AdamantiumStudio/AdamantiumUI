using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;

namespace Adamantium.UI.Core.Media;

/// <summary>
/// A geometry drawn under a matrix: its <see cref="Source"/>'s outline, triangles and curves - filled as the source
/// fills them - with their points put through <see cref="Matrix"/>. Unlike a matrix given to the drawing, which scales
/// the pen with the geometry, the stroke is made from the points moved, so a pen keeps its thickness - what a shape's
/// Stretch needs. It does not follow the source: whoever draws it sets <see cref="Source"/> again before each drawing,
/// which takes in a change of the source since.
/// </summary>
internal sealed class TransformedGeometry : Geometry
{
    private Geometry _source;
    private int _sourceVersion = -1;
    private Matrix4x4<double> _matrix = Matrix4x4<double>.Identity;

    /// <summary>The geometry drawn; set again, the change it went through since is taken in.</summary>
    public Geometry Source
    {
        get => _source;
        set
        {
            if (ReferenceEquals(value, _source) && (value == null || value.Version == _sourceVersion))
            {
                return;
            }

            _source = value;
            _sourceVersion = value?.Version ?? -1;
            InvalidateGeometry();
        }
    }

    /// <summary>What the source's points are put through.</summary>
    public Matrix4x4<double> Matrix
    {
        get => _matrix;
        set
        {
            if (value == _matrix)
            {
                return;
            }

            _matrix = value;
            InvalidateGeometry();
        }
    }

    public override Rect Bounds => _source == null || _source.Bounds.IsEmpty
        ? Rect.Empty
        : _source.Bounds.TransformToAABB(_matrix);

    // The same source - not copied: many geometries can not be -, under the same matrix.
    public override Geometry Clone() => new TransformedGeometry { Source = _source, Matrix = _matrix };

    public override bool IsEmpty() => _source == null || _source.IsEmpty();

    public override void RecalculateBounds() => _source?.RecalculateBounds();

    // The source's mesh as it made it, moved: what a geometry is drawn from - its points and triangles, and its
    // contours, the fill's edge -, nothing a 3D mesh has besides, which a refit would only work out again.
    protected internal override void ProcessGeometryCore(GeometryType geometryType)
    {
        Mesh.Clear();
        if (_source == null)
        {
            return;
        }

        _source.ProcessGeometry(geometryType);
        var source = _source.Mesh;
        if (source.HasPoints)
        {
            Mesh.SetTopology(source.MeshTopology);
            Mesh.SetPoints(global::Adamantium.Graphics.Core.Models.Mesh.ApplyTransform(source.Points, _matrix));
            if (source.HasIndices)
            {
                Mesh.SetIndices((int[])source.Indices.Clone());
            }
        }

        foreach (var contour in source.Contours)
        {
            if (contour.Points is { Length: > 0 } points)
            {
                var placed = new Vector2<double>[points.Length];
                Vector2<double>.TransformCoordinate(points, _matrix, placed);
                Mesh.AddContour(placed, contour.IsGeometryClosed);
            }
        }
    }

    private protected override bool AppendCurves(Curves.PathCurveBuilder builder)
    {
        if (_source == null)
        {
            return true;
        }

        builder.Append(_source.CurvesForDrawing, _matrix);
        return true;
    }

    protected internal override List<(Vector2<double>[] Points, bool IsClosed)> FiguresCore()
    {
        if (_source == null)
        {
            return [];
        }

        var figures = _source.GetFigures();
        foreach (var (points, _) in figures)
        {
            Vector2<double>.TransformCoordinate(points, _matrix, points);
        }

        return figures;
    }

    internal override (List<Vector2<double>[]> Rings, FillRule Rule) Area()
    {
        if (_source == null)
        {
            return ([], FillRule.EvenOdd);
        }

        var (rings, rule) = _source.Area();
        var moved = new List<Vector2<double>[]>(rings.Count);
        foreach (var ring in rings)
        {
            var points = new Vector2<double>[ring.Length];
            Vector2<double>.TransformCoordinate(ring, _matrix, points);
            moved.Add(points);
        }

        return (moved, rule);
    }

    protected internal override FillRule CurveFillRule => _source?.CurveFillRule ?? FillRule.NonZero;

    protected internal override bool EnclosesArea => _source?.EnclosesArea ?? true;

    protected internal override bool TrianglesAreGiven => _source?.TrianglesAreGiven ?? false;

    protected internal override bool ContoursAreFillBoundary => _source?.ContoursAreFillBoundary ?? false;

    protected internal override bool ContoursAreStrokePaths => _source?.ContoursAreStrokePaths ?? false;

    // The source's cut box where its mesh lies - under its own transform -, moved.
    protected internal override Rect? FillCutBox =>
        _source != null && Fill.PreparedFill.CutBoxOf(_source) is { } box ? box.TransformToAABB(_matrix) : null;
}
