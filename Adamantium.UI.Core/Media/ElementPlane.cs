using Adamantium.Mathematics;

namespace Adamantium.UI.Core.Media;

/// <summary>The plane an element lies in - z = 0 of its own space - as a transform shows it: a point on the screen found
/// on it along the line of sight, so a control turned in depth is found where it shows, not where the screen's plane
/// cuts its space.</summary>
internal static class ElementPlane
{
    /// <summary>The point of the element's plane that <paramref name="transform"/> (the element's space to the screen's)
    /// puts at <paramref name="point"/>; false when the plane covers no point there: seen edge-on, or - in perspective -
    /// the point found is behind the eye, where the plane is never drawn.</summary>
    /// <remarks>Depth leaves the screen's x and y alone, so rows and columns 1, 2 and 4 map the plane to the screen as a
    /// 3x3 matrix; its inverse is exact for turns and perspective, and the same as the whole inverse for flat transforms.
    /// </remarks>
    public static bool TryFindPointUnder(Matrix4x4F transform, Vector2<double> point, out Vector2<double> local)
    {
        double a = transform.M11, b = transform.M12, c = transform.M14;
        double d = transform.M21, e = transform.M22, f = transform.M24;
        double g = transform.M41, h = transform.M42, k = transform.M44;

        // (x, y, 1) times the adjugate: the point back on the plane, in homogeneous form.
        var x = point.X;
        var y = point.Y;
        var u = x * (e * k - f * h) + y * (f * g - d * k) + (d * h - e * g);
        var v = x * (c * h - b * k) + y * (a * k - c * g) + (b * g - a * h);
        var w = x * (b * f - c * e) + y * (c * d - a * f) + (a * e - b * d);
        local = new Vector2<double>(u / w, v / w);
        // The found point taken forward again: its depth divisor is positive only in front of the eye.
        return double.IsFinite(local.X) && double.IsFinite(local.Y) && c * local.X + f * local.Y + k > 0;
    }

    /// <summary>The point of the element's plane under <paramref name="point"/> (<see cref="TryFindPointUnder"/>); seen
    /// edge-on, where the whole inverse puts it - a pointer held by the element still has a place to give.</summary>
    public static Vector2<double> PointUnder(Matrix4x4F transform, Vector2<double> point)
    {
        if (TryFindPointUnder(transform, point, out var local))
        {
            return local;
        }

        var back = Vector3F.TransformCoordinate(new Vector3F((float)point.X, (float)point.Y, 0),
            Matrix4x4F.Invert(transform));
        return new Vector2<double>(back.X, back.Y);
    }
}
