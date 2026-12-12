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
    public static bool TryFindPointUnder(Matrix4x4F transform, Vector2<double> point, out Vector2<double> local)
    {
        // The line of sight through the point - two of its points, at two depths - taken back into the element's space,
        // where the element lies flat; there the line meets it at z = 0.
        var toScreen = transform.As<double>();
        var back = Matrix4x4<double>.Invert(toScreen);
        var near = Vector3.TransformCoordinate(new Vector3<double>(point.X, point.Y, 0), back);
        var far = Vector3.TransformCoordinate(new Vector3<double>(point.X, point.Y, 1), back);
        var t = near.Z / (near.Z - far.Z);
        local = new Vector2<double>(near.X + (far.X - near.X) * t, near.Y + (far.Y - near.Y) * t);

        // Edge-on, the line runs along the plane and meets it nowhere. In perspective, the point found taken forward
        // again has a positive depth divisor only in front of the eye.
        return double.IsFinite(local.X) && double.IsFinite(local.Y) &&
               local.X * toScreen.M14 + local.Y * toScreen.M24 + toScreen.M44 > 0;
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
